using Apap.Games.AzurPromilia.Base;

namespace Apap.Algorithms;

internal static partial class Program
{
    private static void CheckLaunchWindow()
    {
        var grounded = new ConfirmTracker(2, 2);
        Check(!grounded.ConfirmCurrent(true, 4500, 120) && !grounded.ConfirmCurrent(true, 4500, 120) &&
            !grounded.ConfirmCurrent(true, 4619, 120) && grounded.ConfirmCurrent(true, 4620, 120),
            "launch evidence requires two distinct samples spaced at least 120 ms apart");
        grounded.Reset();
        Check(!grounded.ConfirmCurrent(true, 4800, 120), "losing the view invalidates earlier launch samples");
        Check(LaunchWindow.CanSample(1, 4500, 4500, 1000, true) &&
            LaunchWindow.CanSample(1, 5699, 5199, 1000, true) &&
            !LaunchWindow.CanSample(1, 4500, 4501, 1000, true) &&
            !LaunchWindow.CanSample(1, 4499, 4499, 1000, true) &&
            !LaunchWindow.CanSample(0, 4600, 4550, 1000, true) &&
            !LaunchWindow.CanSample(1, 5001, 4500, 1000, true), "launch retry checks both capture and observation clocks");
        Check(LaunchWindow.CanSample(1, 4600, 4550, 1000, true) &&
            !LaunchWindow.CanSample(2, 4600, 4550, 1000, true) &&
            !LaunchWindow.CanSample(1, 4600, 4550, 1000, false) &&
            !LaunchWindow.CanSample(1, 4600, 4499, 1000, true) &&
            !LaunchWindow.CanSample(1, 5200, 4600, 1000, true) &&
            !LaunchWindow.CanSample(1, 5700, 5650, 1000, true), "one launch retry only on recent ground evidence");
    }
}
