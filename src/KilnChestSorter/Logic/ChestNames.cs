namespace KilnChestSorter.Logic;

/// <summary>What the sorter understands of a chest name.</summary>
/// <param name="Categories">The categories it mentions.</param>
/// <param name="Ignored">Its other words.</param>
public sealed record ReadName(IReadOnlyList<string> Categories, IReadOnlyList<string> Ignored)
{
    /// <summary>True when the chest is sorted as one without a name.</summary>
    public bool IsUnknown => Categories.Count == 0;
}

/// <summary>A named chest near the player.</summary>
public sealed record NamedChest(NearbyChest Chest, ReadName Read);

/// <summary>Helps to name chests.</summary>
public static class ChestNames
{
    /// <summary>Reads a name as the sorter does.</summary>
    public static ReadName Read(string? name, CategorySet set) => new(set.MatchChest(name), set.Ignored(name));

    /// <summary>The chests with a name: first those whose name mentions no category, then the nearest.</summary>
    public static IReadOnlyList<NamedChest> Of(IEnumerable<NearbyChest> chests, CategorySet? set) => set == null ? [] :
        [.. chests.Where(c => !string.IsNullOrWhiteSpace(c.Name)).Select(c => new NamedChest(c, Read(c.Name, set)))
            .OrderByDescending(c => c.Read.IsUnknown).ThenBy(c => c.Chest.Distance)];
}
