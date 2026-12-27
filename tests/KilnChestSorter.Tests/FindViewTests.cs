using Kiln;
using KilnChestSorter.Find;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

/// <summary>What the find window lists, and the chests it shows.</summary>
public sealed class FindViewTests
{
    private const uint Logs = 1, Resin = 2, Iron = 3, Rake = 4;

    private static readonly CategorySet Set = CategorySet.Of([("Minerais", ["métaux"], [Iron]), ("Bois", [], [Logs, Resin, 99]), ("Écorces", [], [])]);
    private readonly FindView _view = new();

    public FindViewTests()
    {
        _view.Items([new(Iron, "Ore_Iron", "Iron Ore"), new(Logs, "Wood_Logs", "Wood Logs"), new(Resin, "Resin", "Resin"), new(Rake, "Rake", "Rake")],
            id => id switch { Logs => "Bûches", Resin => "Résine", Iron => "Minerai de fer", _ => "Râteau" });
        _view.Categories(Set);
    }

    [Fact]
    public void Without_a_word_every_item_is_there_by_name() =>
        Assert.Equal(["Bûches: Bois", "Minerai de fer: Minerais", "Râteau: ", "Résine: Bois"], Shown(_view.Find("  ")));

    [Theory]
    [InlineData("buch", "Bûches: Bois")]
    [InlineData("wood", "Bûches: Bois")]
    [InlineData("RAT", "Râteau: ")]
    [InlineData("xyz", "")]
    public void An_item_is_found_with_its_category(string typed, string found) => Assert.Equal(found, string.Join('|', Shown(_view.Find(typed))));

    [Fact]
    public void An_item_of_several_categories_has_them_all()
    {
        _view.Categories(CategorySet.Of([("A", [], [Logs]), ("B", [], [Logs])]));
        Assert.Equal(["A", "B"], _view.Find("buches").Single().Categories);
    }

    [Fact]
    public void Categories_are_in_the_order_of_the_alphabet() => Assert.Equal(["Bois", "Écorces", "Minerais"], _view.CategoryNames);

    [Fact]
    public void A_category_has_its_items_by_name_and_none_the_game_does_not_name() =>
        Assert.Equal(["Bûches", "Résine"], _view.In("Bois").Select(i => i.Label));

    [Fact]
    public void A_category_deleted_meanwhile_is_empty() => Assert.Empty(_view.In("Gone"));

    [Fact]
    public void The_same_search_is_not_done_again_each_frame()
    {
        var first = _view.Find("bu");
        Assert.Same(first, _view.Find("bu"));
        _view.Categories(CategorySet.Of([("Autre", [], [Logs])]));
        Assert.Equal(["Bûches: Autre"], Shown(_view.Find("bu")));
        Assert.Same(_view.In("Autre"), _view.In("Autre"));
    }

    [Fact]
    public void Before_the_server_answered_there_are_items_without_categories()
    {
        _view.Categories(null);
        Assert.Equal(["Bûches: "], Shown(_view.Find("bu")));
        Assert.Empty(_view.CategoryNames);
    }

    [Fact]
    public void An_item_is_looked_for_in_the_chests_that_hold_it() =>
        Assert.Equal([2u], ChestFinder.WithItem([Chest(1, "Bois"), Chest(2, null, Logs), Chest(3, "Bois", Resin)], Logs, Set).Select(c => c.Id));

    [Fact]
    public void An_item_in_no_chest_leads_to_the_chests_of_its_category() =>
        Assert.Equal([1u, 3u], ChestFinder.WithItem([Chest(1, "bois"), Chest(2, "Minerais"), Chest(3, "Minerais, Bois")], Logs, Set).Select(c => c.Id));

    [Fact]
    public void An_item_without_a_category_in_no_chest_is_nowhere() =>
        Assert.Empty(ChestFinder.WithItem([Chest(1, "Bois"), Chest(2, null, Iron)], Rake, Set));

    [Theory]
    [InlineData("Minerais", 2)]
    [InlineData("Bois", 1)]
    [InlineData("Gone", 0)]
    public void A_category_is_in_the_chests_named_after_it_or_its_words(string category, int found) =>
        Assert.Equal(found, ChestFinder.OfCategory([Chest(1, "Métaux"), Chest(2, "MINERAI"), Chest(3, "Bois"), Chest(4, null, Iron)], category, Set).Count);

    // The world's own chests are for the players to discover.
    [Fact]
    public void Only_the_chests_the_server_names_are_looked_at()
    {
        var chests = ChestFinder.Allowed([Chest(1, null, Logs), Chest(2, null, Logs)], new HashSet<uint> { 2, 7 });
        Assert.Equal([2u], chests.Select(c => c.Id));
    }

    [Theory]
    [InlineData("Prop_Storage_24_T1_Box", null, true)]
    [InlineData("Prop_Decoration_T1_Storage_24_Magic", null, true)]
    [InlineData("Prop_Storage_40_T5_Chest_Silver", null, true)]
    [InlineData("Prop_Storage_Loot_Drop_Station_T1", null, false)]
    [InlineData("Farm_Tree_Apple", null, false)]
    [InlineData("MyMod_BigCoffer", "Bois", true)]   // a chest of another mod: a name proves it
    [InlineData(null, null, false)]
    public void A_container_in_a_base_is_a_chest_by_its_kind_or_its_name(string? template, string? name, bool chest) =>
        Assert.Equal(chest, ChestFinder.IsChest(template, name));

    [Fact]
    public void The_categories_arrive_in_the_game_as_the_server_has_them()
    {
        var sent = CategoriesMessage.Of(7, Set);
        var writer = new NetWriter();
        sent.Encode(writer);
        var reader = new NetReader(writer.ToArray());
        var got = CategoriesMessage.Decode(ref reader);
        Assert.Equal(7u, got.Revision);
        Assert.True(got.Allowed);
        var set = got.ToSet();
        Assert.Equal(Set.Names, set.Names);
        Assert.Equal(["métaux"], set.WordsOf("Minerais"));
        Assert.Equal([Logs, Resin, 99u], set.ItemsOf("Bois").Order());
        Assert.Equal(["Minerais"], set.MatchChest("metal, métaux"));
    }

    [Fact]
    public void The_chests_arrive_in_the_game()
    {
        var writer = new NetWriter();
        new ChestsMessage([5, 4294967295]).Encode(writer);
        var reader = new NetReader(writer.ToArray());
        Assert.Equal([5u, 4294967295u], ChestsMessage.Decode(ref reader).Chests);
    }

    private static IEnumerable<string> Shown(IEnumerable<FoundItem> items) => items.Select(i => $"{i.Label}: {string.Join(", ", i.Categories)}");
    private static NearbyChest Chest(uint id, string? name, params uint[] items) => new(id, name, id, items.ToHashSet());
}
