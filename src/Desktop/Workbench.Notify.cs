using Apap.Games.AzurPromilia;

namespace Apap.Desktop;

// A new notification needs an id here, its switch in the settings tab and one Notify call.
internal sealed partial class Workbench
{
    private const string PatrolReport = "patrol.report", PatrolEmpty = "patrol.empty", SpecialFind = "special.find";
    private static readonly TimeSpan NotifyGrace = TimeSpan.FromSeconds(30);
    private readonly CancellationTokenSource _notifyStop = new();
    private readonly Lock _notifyGate = new();
    private Task _notifying = Task.CompletedTask;
    private string NotifyFile => Path.Combine(_root, "notifications.json");

    private NotifyOptions NotifySettings()
    {
        lock (_notifyGate)
        {
            // The window and the child session share this file, so neither keeps a copy.
            try { if (File.Exists(NotifyFile)) return JsonFile.Read<NotifyOptions>(NotifyFile).Checked(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or DataError)
            { _log.Add("notify.settings", ex.GetType().Name); }
            return new([], [PatrolReport]);
        }
    }

    private async Task<object> NotifyCommand(string command, JsonElement body, CancellationToken cancel)
    {
        if (command == "testNotify")
        {
            var target = Body<NotifyTarget>(body).Checked();
            await SendNotice(target, new("test", _text("notify.testTitle"), _text("notify.testText"),
                [new(_text("notify.testTitle"), AtlasTiles.SamplePicture())]), cancel).ConfigureAwait(false);
        }
        else if (command == "setNotify")
        {
            var next = Body<NotifyOptions>(body).Checked();
            lock (_notifyGate) JsonFile.Save(NotifyFile, next);
        }
        return NotifySettings();
    }

    /// <summary>Send in the background. The content is only built when a destination wants the event.</summary>
    private void Notify(string id, Func<CancellationToken, Task<Notice?>> create)
    {
        lock (_notifyGate)
        {
            var previous = _notifying;
            _notifying = Task.Run(async () =>
            {
                await previous.ConfigureAwait(false);
                try
                {
                    var options = NotifySettings();
                    if (options.Targets.Length == 0 || !options.Events.Contains(id)) return;
                    if (await create(_notifyStop.Token).ConfigureAwait(false) is not { } notice || !options.Events.Contains(notice.Event)) return;
                    await Task.WhenAll(options.Targets.Select(async target =>
                    {
                        try { await SendNotice(target, notice, _notifyStop.Token).ConfigureAwait(false); }
                        catch (Exception error) when (error is DataError or OperationCanceledException) { /* Logged by SendNotice. */ }
                    })).ConfigureAwait(false);
                }
                catch (Exception error) { NoteFault(error, "notify"); }
            });
        }
    }

    private async Task SendNotice(NotifyTarget target, Notice notice, CancellationToken cancel)
    {
        string detail = $"event={notice.Event} kind={target.Kind} pictures={notice.Pictures.Length}";
        try
        {
            await Notifications.SendAsync(target, notice, cancel).ConfigureAwait(false);
            _log.Add("notify.sent", detail);
        }
        catch (Exception error) when (error is DataError or OperationCanceledException)
        {
            string reason = (error as DataError)?.InnerException?.Message ?? error.GetType().Name;
            _log.Add((error as DataError)?.Key ?? "error.cancelled", $"{detail} {reason}", failure: true);
            throw;
        }
    }

    private Task FinishNotifications()
    {
        _notifyStop.CancelAfter(NotifyGrace);
        lock (_notifyGate) return _notifying;
    }

    private void ReportPatrol(long after, long through, bool stopped) => Notify(PatrolReport, async cancel =>
    {
        await _journal.FlushAsync(cancel).ConfigureAwait(false);
        return PatrolNotice(after, through, stopped);
    });

    // Follows the alert sound, so a message and a ring always mean the same find.
    private void ReportFind(LogLine entry) => Notify(SpecialFind, async cancel =>
    {
        // The position and the picture are saved just after the sighting is logged.
        string[] tracks = entry.Key == "discovery.verified" ? entry.Detail.Split(' ', StringSplitOptions.RemoveEmptyEntries) : [];
        FindView? view = null;
        string map = "";
        for (int i = 0; i < 8 && view?.Shot == null; i++)
        {
            await Task.Delay(1000, cancel).ConfigureAwait(false);
            await _journal.FlushAsync(cancel).ConfigureAwait(false);
            var found = _journal.ReadDiscoveries().LastOrDefault(m => tracks.Length > 0 ? tracks.Contains(m.Proof?.Track) :
                m.Item.Detail.StartsWith("encounter|", StringComparison.Ordinal) && m.Item.Time >= entry.Time.AddSeconds(-5));
            if (found == null) continue;
            map = found.Item.MapId;
            bool rough = found.Proof?.Estimate is { } span && span.Start != span.End;
            view = View(_kiboResources.Single(found, KiboCatalog), found.Item, KiboCatalog(map), NotifyAssets(map), rough);
        }
        string title = _text("notify.found");
        if (view == null) return new(SpecialFind, title, "", []);
        title += " · " + view.Name;
        string area = _text("atlas." + map);
        return new(SpecialFind, title, $"{area} · {view.Place}",
            view.Picture is { } jpeg ? [new($"{area} · {view.Name}", jpeg, view.Place)] : [])
            { Brief = view.Picture == null ? null : "" };
    });

    private sealed record FindView(string Name, string Place, byte[]? Shot, byte[]? Picture);

    private GameAssets? NotifyAssets(string map)
    {
        try { return _library.AssetsFor(map); }
        catch (Exception error) when (error is DataError or JsonException or IOException or UnauthorizedAccessException)
        {
            NoteFault(error, "notify");
            return null;
        }
    }

    private FindView View(DiscoverySnapshot snapshot, Discovery item, KiboMap catalog, GameAssets? assets, bool rough = false)
    {
        var info = _kiboResources.Detail(_root, catalog, KiboResources.Lookup(_journal, snapshot, item.Id, item.MapId));
        var habitat = _kiboResources.Association(catalog, snapshot, item).Habitat;
        string name = habitat?.Label ?? info.Sites.FirstOrDefault()?.Label ?? _text("notify.unknownKibo");
        bool located = !snapshot.Unlocated(item);
        var near = located ? assets?.NearestTeleport(item.Position) : null;
        string place = !located ? _text("notify.unlocated") : near is { } tp
            ? _text(rough ? "notify.nearRough" : "notify.near").Replace("{name}", tp.Label + (assets!.BossStarts.Any(b => b.Label == tp.Label) ? _text("notify.bossTeleport") : ""))
                .Replace("{way}", _text("notify.way" + tp.Compass)).Replace("{n}", tp.Meters.ToString())
            : $"x {item.Position.X:F0}, y {item.Position.Y:F0}";
        // The stationary check gives the clearest view of the icon.
        var evidence = info.Evidence.Where(e => e.Icon != null).OrderByDescending(e => e.Reason == "kibo.passed")
            .ThenByDescending(e => e.World).FirstOrDefault() ?? info.Evidence.FirstOrDefault();
        byte[]? shot = evidence == null ? null : KiboImage(new Uri(evidence.Url).AbsolutePath);
        return new(name, place, shot, _tiles.FindPicture(located ? assets : null, item.Position, near?.At, shot, evidence?.Icon));
    }

    private Notice? PatrolNotice(long after, long through, bool stopped)
    {
        var runs = _journal.RunsBetween("patrol", after, through);
        if (runs.Count == 0) return null;
        var snapshot = _kiboResources.PatrolFinds(_journal, runs.Select(r => r.Batch).Distinct(), KiboCatalog);
        var finds = snapshot.Rows.Where(d => d.Review != "falsePositive" && d.Kind is "discovery.special" or "discovery.suspectSpecial").ToArray();
        int suspects = finds.Count(d => d.Kind == "discovery.suspectSpecial");
        string Fill(string key, object value) => _text(key).Replace("{n}", value.ToString());
        string title = $"{Fill("notify.patrolTitle", GameDay.Of(runs[0].Started).ToString("MM-dd"))} · " +
            (finds.Length == 0 ? _text("notify.patrolNone") : Fill("notify.patrolCount", finds.Length)) +
            (suspects > 0 ? Fill("notify.patrolSuspects", suspects) : "");
        List<string> text = [], brief = [];
        var pictures = new List<NotifyPicture>();
        int number = 0, group = 0;
        foreach (string map in runs.Select(r => r.MapId).Distinct())
        {
            var found = finds.Where(d => d.MapId == map).OrderBy(d => d.Time).ToArray();
            string area = _text("atlas." + map);
            text.Add($"{area} · {Fill("notify.patrolCount", found.Length)}");
            brief.Add($"**{area}** · {Fill("notify.patrolCount", found.Length)}");
            var catalog = KiboCatalog(map);
            var assets = found.Length == 0 ? null : NotifyAssets(map);
            foreach (var item in found)
            {
                var view = View(snapshot, item, catalog, assets);
                string name = view.Name + (item.Kind == "discovery.suspectSpecial" ? _text("notify.suspect") : "");
                text.Add($"{++number}. {name} · {view.Place}");
                brief.Add(view.Picture == null ? text[^1] : $"`{number}` {name}");
                if (view.Picture is { } jpeg) pictures.Add(new($"{number} · {area} · {name}", jpeg, view.Place, group));
            }
            group++;
        }
        var notes = new List<string>();
        int missed = runs.GroupBy(r => (r.Batch, r.Slot)).Count(g => !g.Any(r => r.Status == "task.done"));
        if (missed > 0) notes.Add(Fill("notify.patrolMissed", missed));
        if (stopped) notes.Add(_text("notify.patrolStopped"));
        return new(finds.Length == 0 ? PatrolEmpty : PatrolReport, title, string.Join('\n', text.Concat(notes)), [.. pictures])
            { Brief = string.Join('\n', brief.Concat(notes)) };
    }
}
