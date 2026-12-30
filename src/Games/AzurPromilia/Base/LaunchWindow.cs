namespace Apap.Games.AzurPromilia.Base;

// The frame clock, not the number of control-loop ticks, establishes a second ground observation.
internal static class LaunchWindow
{
    internal const int VerifyMs = 3500, RetryUntilMs = 4700;
    internal static bool Open(int attempt, long now, long launch) =>
        attempt == 1 && now - launch is >= VerifyMs and < RetryUntilMs;

    internal static bool CanSample(int attempt, long now, long captured, long launch, bool onFoot) =>
        onFoot && Open(attempt, now, launch) &&
        captured >= launch + VerifyMs && now - captured is >= 0 and <= 500;
}
