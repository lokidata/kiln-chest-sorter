namespace KilnChestSorter.Logic;

/// <summary>Finds items by the names a player may type, as the page in Kilnwarden does.</summary>
public static class ItemSearch
{
    /// <summary>The items whose names hold every word of <paramref name="query"/>, best first, with the name to show.</summary>
    /// <param name="items">Every item.</param>
    /// <param name="nameOf">An item's name in the player's language; null without one.</param>
    /// <param name="query">What the player typed. Nothing is found for an empty one.</param>
    public static IReadOnlyList<(ItemName Item, string Label)> Find(IReadOnlyList<ItemName> items, Func<uint, string?> nameOf, string query)
    {
        var words = Words.Fold(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return [];

        var found = new List<(ItemName Item, string Label, string Folded)>();
        foreach (var item in items)
        {
            var label = nameOf(item.Id) ?? (item.Shown.Length > 0 ? item.Shown : item.Name);
            var all = Words.Fold($"{label}\n{item.Shown}\n{item.Name}");
            if (words.All(w => all.Contains(w, StringComparison.Ordinal))) found.Add((item, label, Words.Fold(label)));
        }

        var shared = found.GroupBy(f => f.Label).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        return [.. found
            .OrderBy(f => f.Item.Shown.Length == 0)   // items the game has no name for: test items, projectiles
            .ThenBy(f => !f.Folded.StartsWith(words[0], StringComparison.Ordinal))
            .ThenBy(f => f.Folded, StringComparer.Ordinal)
            .ThenBy(f => f.Item.Name, StringComparer.Ordinal)
            .Select(f => (f.Item, shared.Contains(f.Label) ? $"{f.Label} [{f.Item.Name}]" : f.Label))];
    }
}
