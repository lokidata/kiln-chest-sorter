namespace KilnChestSorter.Logic;

/// <summary>Finds ShroudLink's chestsort, which does the same work.</summary>
public static class Conflict
{
    /// <summary>The name of the chestsort module among those of the process; null when it is not loaded.</summary>
    public static string? Find(IEnumerable<string> modules) =>
        modules.FirstOrDefault(m => m.Equals("chestsort.dll", StringComparison.OrdinalIgnoreCase));
}
