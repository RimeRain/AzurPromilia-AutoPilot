namespace Apap.Core;

public sealed partial class Engine
{
    public Func<long, CancellationToken, Task<bool>?>? RecoverInput { get; init; }

    // A visit borrows input, but does not cancel the parent's pulse or reset its clock.
    private void RevokeLocked()
    {
        if (_lease == 0) return;
        if (_run != null) _run.ReleasedAt = Environment.TickCount64;
        _revoke(_lease);
        _lease = 0;
    }

    private void RevokeIfCurrent(RunContext run)
    {
        lock (_gate) if (_run == run) RevokeLocked();
    }

    private void ReleaseLocked()
    {
        RevokeLocked();
        if (_pulse != null)
        {
            _ = _pulse.CancelAsync();
            _pulse = null;
        }
    }
}

public sealed partial class RunContext
{
    public long InputWaitMs { get; private set; }
    public int InputRevision { get; private set; }

    internal async ValueTask CheckInputAsync(Func<long, CancellationToken, Task<bool>?>? recover, CancellationToken pulse)
    {
        long started = NowMs;
        if (recover?.Invoke(_lease, pulse) is not { } pending) return;
        var status = Live.Status;
        Status("task.inputRecovering");
        if (await pending.ConfigureAwait(false)) InputRevision++;
        pulse.ThrowIfCancellationRequested();
        InputWaitMs += NowMs - started;
        Status(status);
    }
}
