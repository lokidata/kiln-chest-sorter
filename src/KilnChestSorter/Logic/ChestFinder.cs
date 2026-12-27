using System.Text.RegularExpressions;

namespace KilnChestSorter.Logic;

/// <summary>Which chests to show a player who looks for something.</summary>
public static partial class ChestFinder
{
    /// <summary>True for a container of a base that is a chest. The game does not tell it from a fruit tree or a well, but
    /// the name of its kind does ("Prop_Storage_24_T1_Box"), and so does a name given by a player.</summary>
    /// <param name="template">The name of its kind.</param>
    /// <param name="name">The name a player gave it.</param>
    public static bool IsChest(string? template, string? name) => !string.IsNullOrWhiteSpace(name) || (template != null && Storage().IsMatch(template));

    /// <summary>The chests the server says are the players'.</summary>
    public static IReadOnlyList<NearbyChest> Allowed(IEnumerable<NearbyChest> chests, IReadOnlySet<uint> players) => [.. chests.Where(c => players.Contains(c.Id))];

    /// <summary>The chests that hold an item, or else those named after its categories.</summary>
    public static IReadOnlyList<NearbyChest> WithItem(IReadOnlyList<NearbyChest> chests, uint item, CategorySet set)
    {
        IReadOnlyList<NearbyChest> holding = [.. chests.Where(c => c.Items.Contains(item))];
        return holding.Count > 0 ? holding : [.. chests.Where(c => set.MatchChest(c.Name).Any(n => set.Contains(n, item)))];
    }

    /// <summary>The chests named after a category.</summary>
    public static IReadOnlyList<NearbyChest> OfCategory(IEnumerable<NearbyChest> chests, string category, CategorySet set) =>
        [.. chests.Where(c => set.MatchChest(c.Name).Contains(category))];

    [GeneratedRegex(@"_Storage_\d+(_|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Storage();
}
