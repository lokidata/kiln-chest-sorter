using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class ChestNamesTests
{
    private static readonly CategorySet Set = CategorySet.Read("""{"categories": {"Bois": {}, "Minerais": {}}}""", []);

    private static NearbyChest Chest(uint id, string? name, double distance) => new(id, name, distance, new HashSet<uint>());

    [Fact]
    public void A_name_is_read_as_the_sorter_reads_it()
    {
        var read = ChestNames.Read("Minerais, bois du nord", Set);
        Assert.Equal(["Minerais", "Bois"], read.Categories);
        Assert.Equal(["du", "nord"], read.Ignored);
        Assert.False(read.IsUnknown);
        Assert.True(ChestNames.Read("Boiss", Set).IsUnknown);
    }

    [Fact]
    public void The_named_chests_are_listed_with_the_unknown_names_first()
    {
        var names = ChestNames.Of([Chest(1, "Bois", 2), Chest(2, null, 1), Chest(3, "Boiss", 9), Chest(4, " ", 1), Chest(5, "Minerais", 1), Chest(6, "Truc", 4)], Set);
        Assert.Equal([6u, 3, 5, 1], names.Select(n => n.Chest.Id));
        Assert.Equal([true, true, false, false], names.Select(n => n.Read.IsUnknown));
    }

    [Fact]
    public void Without_categories_there_is_nothing_to_say() => Assert.Empty(ChestNames.Of([Chest(1, "Bois", 2)], null));
}
