using System.Diagnostics;
using Apap.Windows;

namespace Apap.Desktop;

// The short-lived process behind --run, --stop and --list. It never shows a window: its caller may be unattended.
internal static class ExternalClient
{
    private static readonly TimeSpan StartLimit = TimeSpan.FromMinutes(2);

    internal static async Task<int> RunAsync(string[] args)
    {
        ExternalCommand? command = null;
        ExternalResult result;
        try
        {
            command = ExternalCommand.Parse(args)!;
            if (command.Result != null) command = command with { Result = Path.GetFullPath(command.Result) };
            if (command.Data != null) command = command with { Data = Path.GetFullPath(command.Data) };
            // A result left by an earlier run must not pass for this one.
            if (File.Exists(command.Result)) File.Delete(command.Result);
            result = await SendAsync(command);
        }
        catch (Exception error)
        {
            result = ExternalResult.Refused(error switch
            {
                DataError problem => problem.Key,
                UnauthorizedAccessException => "storage.access",
                IOException => "storage.io",
                _ => "cli.unavailable"
            });
        }
        if (result.Error != null) result = result with { Message = Program.Text(result.Error) };
        try
        {
            using var output = Console.OpenStandardOutput();
            await output.WriteAsync(CallerConsole.Encoding().GetBytes(JsonSerializer.Serialize(result, JsonFile.Options)));
        }
        catch (IOException) { /* The caller closed its end. */ }
        try { if (command?.Result != null) JsonFile.Save(command.Result, result); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The run itself has ended. Its exit code stays true unless it would report a success nobody can read.
            if (result.ExitCode == 0) return 5;
        }
        return result.ExitCode;
    }

    private static bool Open()
    {
        try
        {
            if (!Mutex.TryOpenExisting(Program.Instance, out var running)) return false;
            running.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException) { return true; }
    }

    private static async Task<ExternalResult> SendAsync(ExternalCommand command)
    {
        bool launched = !Open();
        if (launched)
        {
            if (command.Action == "stop") return new("done");
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, WorkingDirectory = AppContext.BaseDirectory };
            if (command.Data != null)
            {
                start.ArgumentList.Add("--data");
                start.ArgumentList.Add(command.Data);
            }
            using var opened = Process.Start(start);
        }
        var clock = Stopwatch.StartNew();
        string? reply;
        try
        {
            while ((reply = await Ask(command)) == null)
                if (clock.Elapsed > StartLimit) throw new DataError("cli.unavailable");
                else await Task.Delay(250);
        }
        catch (UnauthorizedAccessException) { throw new DataError("cli.unavailable"); }
        // The workbench took the command and went away before answering, so the workflow may have begun.
        catch (IOException) { return new("failed", "cli.lost"); }
        var result = JsonSerializer.Deserialize<ExternalResult>(reply, JsonFile.Options)!;
        // Leave a window the user already had open, and one where another task is running.
        if (launched && (command.Exit || command.Action == "list")) await CloseAsync();
        return result;
    }

    private static Task<string?> Ask(ExternalCommand command) =>
        ExternalPipe.AskAsync(JsonSerializer.Serialize(command, JsonFile.Options), CancellationToken.None);

    private static async Task CloseAsync()
    {
        try
        {
            var reply = await Ask(new("exit"));
            if (reply == null || JsonSerializer.Deserialize<ExternalResult>(reply, JsonFile.Options)!.ExitCode != 0) return;
        }
        catch (IOException) { /* Closing can end the pipe before the reply. */ }
        var clock = Stopwatch.StartNew();
        while (Open() && clock.Elapsed < TimeSpan.FromSeconds(30)) await Task.Delay(200);
    }
}
