using Apap.Plugins.Home;
using Apap.Games.AzurPromilia.Vision;

namespace Apap.Algorithms;

internal static partial class Program
{
    private static void CheckEggSelection()
    {
        Check(EggSelection.Choose(false, true, true, true, false, false) == EggSelection.Decision.Skip, "protection overrides start");
        Check(EggSelection.Choose(false, false, false, false, true, false) == EggSelection.Decision.Retry, "retry missed egg selection");
        Check(EggSelection.Choose(false, false, false, false, false, true) == EggSelection.Decision.Skip, "failed selection advances");
        Check(EggSelection.Choose(false, true, false, false, false, true) == EggSelection.Decision.Skip, "unknown details never start incubation");
        Check(EggSelection.Choose(false, true, false, true, false, false) == EggSelection.Decision.Start, "confirmed ordinary egg");
        Check(EggSelection.Choose(true, true, false, true, false, false) == EggSelection.Decision.Skip, "queued egg cannot start again");
        var first = new EggPage(new(0, 0, 4, 30), 0, 5, false);
        var middle = new EggPage(new(0, 9, 4, 30), 74, 4, false);
        var end = new EggPage(new(0, 12, 4, 30), 0, 5, true);
        Check(middle.Overlap(first, 740) == 3, "partial leading row after scrolling");
        Check(end.Overlap(middle, 740) == 4, "bottom reveals only a trailing row");
    }
}
