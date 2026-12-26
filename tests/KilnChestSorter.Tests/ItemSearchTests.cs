using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class ItemSearchTests
{
    private static readonly IReadOnlyList<ItemName> Items =
        [new(1, "Bread_Corn", "Corn Bread"), new(2, "Bread_Flat", "Flat Bread"), new(3, "Bread_Test"), new(4, "Wood_Logs", "Wood Logs"), new(5, "Egg", "Boiled Egg")];
    private static readonly Dictionary<uint, string> French = new() { [1] = "Pain de maïs", [2] = "Pain plat", [5] = "Œuf dur" };

    [Theory]
    [InlineData("pain", "Pain de maïs|Pain plat")]
    [InlineData("MAIS", "Pain de maïs")]          // no accent, any case
    [InlineData("oeuf", "Œuf dur")]
    [InlineData("  plat   pain ", "Pain plat")]   // words in any order
    [InlineData("flat bread", "Pain plat")]       // the English name
    [InlineData("wood_logs", "Wood Logs")]        // the internal name; no French one, so the English is shown
    [InlineData("pain bois", "")]
    [InlineData("  ", "")]
    public void An_item_is_found_by_the_words_of_its_names(string query, string found) =>
        Assert.Equal(found, string.Join('|', Find(query)));

    [Fact]
    public void Names_that_start_with_the_word_come_first_and_items_without_a_name_last() =>
        Assert.Equal(["Bread Knife", "Corn Bread", "Flat Bread", "A_Bread_Test"],
            ItemSearch.Find([new(3, "A_Bread_Test"), new(2, "F", "Flat Bread"), new(1, "C", "Corn Bread"), new(4, "K", "Bread Knife")], _ => null, "bread")
                .Select(f => f.Label));

    [Fact]
    public void Items_of_the_same_name_are_told_apart_by_their_internal_name() =>
        Assert.Equal(["Sword [Sword_A]", "Sword [Sword_B]"],
            ItemSearch.Find([new(1, "Sword_B", "Sword"), new(2, "Sword_A", "Sword")], _ => null, "sword").Select(f => f.Label));

    private static IEnumerable<string> Find(string query) => ItemSearch.Find(Items, French.GetValueOrDefault, query).Select(f => f.Label);
}
