using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class CategorySetTests
{
    private static readonly ItemName[] Items =
    [
        new(1, "Food_T1_Berry"), new(2, "Food_T1_raw_mushroom"), new(3, "Food_T2_grilled_mushroom"),
        new(4, "Material_T2_Ore_Iron"), new(5, "abc"), new(6, "ac"), new(7, "aba"), new(8, "food_x"),
    ];

    private static CategorySet Read(string categories) => CategorySet.Read("{\"categories\": " + categories + "}", Items);

    private static uint[] ItemsOf(CategorySet set, string category) =>
        [.. Items.Select(i => i.Id).Where(id => set.Contains(category, id))];

    [Fact]
    public void Items_match_by_debug_name_ignoring_case() =>
        Assert.Equal([1u], ItemsOf(Read("""{"Fruit": {"items": ["food_t1_BERRY"]}}"""), "Fruit"));

    [Theory]
    [InlineData("a*b*c", new uint[] { 5 })]
    [InlineData("ab*ba", new uint[0])]
    [InlineData("food", new uint[0])]
    [InlineData("*ORE*", new uint[] { 4 })]
    [InlineData("food_t1_*", new uint[] { 1, 2 })]
    public void Wildcards_match_like_chestsort(string pattern, uint[] expected) =>
        Assert.Equal(expected, ItemsOf(Read("""{"A": {"items": ["PATTERN"]}}""".Replace("PATTERN", pattern)), "A"));

    [Fact]
    public void A_leading_minus_removes_items_listed_before_it() =>
        Assert.Equal([3u], ItemsOf(Read("""{"Mush": {"items": ["*mushroom*", "-*_raw_*"]}}"""), "Mush"));

    [Fact]
    public void A_number_is_an_item_id_even_when_the_catalogue_lacks_it()
    {
        var set = Read("""{"Mush": {"items": ["123"]}}""");
        Assert.True(set.Contains("Mush", 123));
        Assert.Empty(set.UnknownEntries);
    }

    [Fact]
    public void Entries_that_match_nothing_are_listed()
    {
        var set = Read("""{"Mush": {"items": ["nope", "Food_T1_Berry"]}}""");
        Assert.Equal(["Mush: nope"], set.UnknownEntries);
        Assert.True(set.Contains("Mush", 1));
    }

    [Fact]
    public void An_item_is_categorised_when_any_category_holds_it()
    {
        var set = Read("""{"A": {"items": ["abc"]}, "B": {"items": ["ac"]}}""");
        Assert.True(set.IsCategorised(5));
        Assert.True(set.IsCategorised(6));
        Assert.False(set.IsCategorised(7));
    }

    [Theory]
    [InlineData("Décoration")]
    [InlineData("decoration")]
    [InlineData("mes MEUBLES !")]
    public void A_chest_matches_by_category_name_or_word(string chest) =>
        Assert.Equal(["Décoration"], Read("""{"Décoration": {"words": ["meubles"]}}""").MatchChest(chest));

    [Theory]
    [InlineData("Minerai", "Minerais")]
    [InlineData("Minerais", "Minerais")]
    [InlineData("Alchimies", "Alchimie")]
    public void A_final_s_never_matters(string chest, string category) =>
        Assert.Equal([category], Read("""{"Minerais": {}, "Alchimie": {}}""").MatchChest(chest));

    [Fact]
    public void A_word_of_its_own_wins_over_a_plural()
    {
        var set = Read("""{"A": {"words": ["ore1", "sole"]}, "B": {"words": ["soles"]}}""");
        Assert.Equal(["A"], set.MatchChest("Sole"));
        Assert.Equal(["B"], set.MatchChest("Soles"));
    }

    [Fact]
    public void One_word_may_name_several_categories() =>
        Assert.Equal(["Bois", "Minerais"],
            Read("""{"Bois": {"words": ["matériaux"]}, "Minerais": {"words": ["materiaux"]}}""").MatchChest("Matériaux"));

    [Theory]
    [InlineData("Pierres précieuses", "Pierres précieuses")]
    [InlineData("mes PIERRE PRECIEUSE 2", "Pierres précieuses")]
    [InlineData("Bois, pierres-précieuses", "Bois,Pierres précieuses")]
    [InlineData("Argile & Verre", "Argile & Verre")]
    [InlineData("lingots de fer", "Métaux")]
    [InlineData("précieuses pierres", "")]
    [InlineData("précieuses", "")]
    public void A_name_or_word_of_several_words_matches_as_a_whole(string chest, string categories) =>
        Assert.Equal(categories.Split(',', StringSplitOptions.RemoveEmptyEntries),
            Read("""{"Bois": {}, "Pierres précieuses": {}, "Argile & Verre": {}, "Métaux": {"words": ["lingots de fer"]}}""").MatchChest(chest));

    [Fact]
    public void The_longest_name_wins_over_the_words_in_it()
    {
        var set = Read("""{"Pierres": {}, "Pierres précieuses": {}}""");
        Assert.Equal(["Pierres précieuses"], set.MatchChest("Pierres précieuses"));
        Assert.Equal(["Pierres"], set.MatchChest("Pierres"));
        Assert.Equal(["Pierres", "Pierres précieuses"], set.MatchChest("Pierres, pierres précieuses"));
    }

    [Fact]
    public void A_chest_name_keeps_the_order_of_its_words_without_doubles() =>
        Assert.Equal(["Bois", "Minerais"], Read("""{"Minerais": {}, "Bois": {}}""").MatchChest("Bois, Minerais, bois"));

    [Theory]
    [InlineData("BJCK")]
    [InlineData("")]
    [InlineData(null)]
    public void Unknown_words_and_missing_names_match_nothing(string? chest) =>
        Assert.Empty(Read("""{"Bois": {}}""").MatchChest(chest));

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{"categories": []}""")]
    [InlineData("""{"categories": {"Bois": {"items": [4]}}}""")]
    [InlineData("""{"categories": {"Bois": null}}""")]
    public void A_file_without_readable_categories_is_refused(string json) =>
        Assert.Throws<CategoryFileException>(() => CategorySet.Read(json, Items));

    [Fact]
    public void Other_keys_comments_and_trailing_commas_are_fine()
    {
        const string json = """{"_readme": ["x"], /* note */ "categories": {"Bois": {"note": 1, "words": ["bûches",],},}}""";
        Assert.Equal(["Bois"], CategorySet.Read(json, Items).MatchChest("buches"));
    }

    [Fact]
    public void The_default_file_has_the_22_categories_of_chestsort()
    {
        var set = CategorySet.Read(Defaults.Categories, []);
        Assert.Equal(22, set.Names.Count);
        Assert.Equal(["Food", "Wood"], set.MatchChest("food, Wood"));
        Assert.Equal(["Ores"], set.MatchChest("Ore"));
    }

    [Fact]
    public void The_words_of_a_chest_name_that_say_nothing_are_told()
    {
        var set = CategorySet.Read("""{"categories": {"Pierres précieuses": {}, "Bois": {"words": ["bûches"]}}}""", []);
        Assert.Equal(["Grand", "de", "2"], set.Ignored("Grand de Bûches 2"));
        Assert.Equal(["précieux"], set.Ignored("pierre précieuse, précieux"));
        Assert.Empty(set.Ignored("BOIS"));
        Assert.Empty(set.Ignored(null));
    }
}
