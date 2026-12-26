namespace KilnChestSorter.Logic;

/// <summary>A stack in a player's bag.</summary>
public sealed record BagStack(ulong Slot, uint Item, int Count);

/// <summary>A chest and the name a player gave it.</summary>
public sealed record ChestInfo(uint Entity, string? Name);

/// <summary>A chest that takes a stack, and the category of its name that says so.</summary>
public sealed record Target(uint Chest, string Category);

/// <summary>A stack and the chests to try for it, in order.</summary>
public sealed record PlannedMove(BagStack Stack, IReadOnlyList<Target> Targets);

/// <summary>Decides which stacks go to which named chests.</summary>
public static class SortPlanner
{
    /// <summary>The moves for a bag, in bag order. Chests are tried in the order given.</summary>
    public static IReadOnlyList<PlannedMove> Plan(IEnumerable<BagStack> bag, IEnumerable<ChestInfo> chests, CategorySet categories)
    {
        var named = chests.Select(c => (c.Entity, Categories: categories.MatchChest(c.Name))).Where(c => c.Categories.Count > 0).ToList();
        var moves = new List<PlannedMove>();
        foreach (var stack in bag)
        {
            var targets = new List<Target>();
            foreach (var chest in named)
                if (chest.Categories.FirstOrDefault(c => categories.Contains(c, stack.Item)) is { } category)
                    targets.Add(new Target(chest.Entity, category));
            if (targets.Count > 0) moves.Add(new PlannedMove(stack, targets));
        }
        return moves;
    }

    /// <summary>The items of a bag that have a category: a station must not put them away before the named chests had them.</summary>
    public static IReadOnlySet<uint> ToProtect(IEnumerable<BagStack> bag, CategorySet categories) =>
        bag.Select(s => s.Item).Where(categories.IsCategorised).ToHashSet();
}
