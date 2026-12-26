using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class SortPlannerTests
{
    private const uint Log = 1, Iron = 2, Key = 3, Coal = 4;

    private static readonly CategorySet Set = CategorySet.Read(
        """{"categories": {"Wood": {"items": ["1", "4"]}, "Ores": {"items": ["2", "4"]}}}""", []);

    private static IReadOnlyList<PlannedMove> Plan(BagStack[] bag, params ChestInfo[] chests) => SortPlanner.Plan(bag, chests, Set);

    [Fact]
    public void A_stack_goes_to_the_chest_of_its_category()
    {
        var log = new BagStack(10, Log, 5);
        var move = Assert.Single(Plan([log], new ChestInfo(100, "Ores"), new ChestInfo(101, "Wood")));
        Assert.Equal(log, move.Stack);
        Assert.Equal([new Target(101, "Wood")], move.Targets);
    }

    [Fact]
    public void Chests_without_a_category_word_are_never_targets() =>
        Assert.Empty(Plan([new BagStack(10, Log, 5)], new ChestInfo(100, null), new ChestInfo(101, "My things")));

    [Fact]
    public void Several_matching_chests_are_kept_in_visiting_order()
    {
        var move = Assert.Single(Plan([new BagStack(10, Log, 5)], new ChestInfo(102, "Wood 2"), new ChestInfo(101, "Wood 1")));
        Assert.Equal([new Target(102, "Wood"), new Target(101, "Wood")], move.Targets);
    }

    [Fact]
    public void An_item_of_two_categories_of_one_chest_is_planned_once_under_the_first_word_of_the_name()
    {
        var move = Assert.Single(Plan([new BagStack(10, Coal, 5)], new ChestInfo(100, "Ores, Wood")));
        Assert.Equal([new Target(100, "Ores")], move.Targets);
    }

    [Fact]
    public void Items_without_a_category_are_not_planned() =>
        Assert.Empty(Plan([new BagStack(10, Key, 1)], new ChestInfo(100, "Wood, Ores")));

    [Fact]
    public void Only_categorised_items_are_protected_once_each() =>
        Assert.Equal([Log, Iron], SortPlanner.ToProtect(
            [new BagStack(10, Log, 5), new BagStack(11, Key, 1), new BagStack(12, Iron, 2), new BagStack(13, Log, 9)], Set).Order());
}
