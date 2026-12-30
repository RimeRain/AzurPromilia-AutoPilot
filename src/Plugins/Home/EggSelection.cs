namespace Apap.Plugins.Home;

internal static class EggSelection
{
    internal enum Decision { Wait, Retry, Skip, Start }

    internal static Decision Choose(bool queued, bool selected, bool protectedEgg, bool confirmed,
        bool retryDue, bool expired)
    {
        if (queued || selected && protectedEgg) return Decision.Skip;
        if (selected && confirmed) return Decision.Start;
        if (expired) return Decision.Skip;
        return !selected && retryDue ? Decision.Retry : Decision.Wait;
    }

}
