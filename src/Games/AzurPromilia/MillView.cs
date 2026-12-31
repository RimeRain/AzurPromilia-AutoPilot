namespace Apap.Games.AzurPromilia;

internal static class MillView
{
    public static int[] RecipesBySlot(IEnumerable<(int Slot, int Recipe)> labels)
    {
        var slots = Enumerable.Repeat(-1, 7).ToArray();
        foreach (var (slot, recipe) in labels)
        {
            if (slot is < 0 or >= 7 || recipe is < 0 or >= 7 || slots[slot] == recipe) continue;
            if (slots[slot] >= 0 || slots.Contains(recipe)) return Enumerable.Repeat(-1, 7).ToArray();
            slots[slot] = recipe;
        }
        return slots;
    }
}
