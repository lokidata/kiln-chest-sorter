using System.Text.Json.Nodes;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class CategoryEditTests
{
    private static readonly ItemName Logs = new(1, "Wood_Logs"), Palm = new(2, "Wood_Palm"), Iron = new(3, "Iron_Bar"), Nameless = new(4, "");
    private static readonly ItemName[] Items = [Logs, Palm, Iron, Nameless];

    private const string File = """
        {"_readme": ["Hello"], "categories": {
          "Wood": {"words": ["planks"], "items": ["Wood_Logs"]},
          "Ores": {"words": [], "items": ["iron_bar"]},
          "All": {"items": []}}, "other": 1}
        """;

    [Fact]
    public void Moving_an_item_takes_it_out_of_its_category()
    {
        var text = Edit(File, e => e.Move(Iron, "Ores", "Wood"));
        Assert.Equal(["Wood_Logs", "Iron_Bar"], Entries(text, "Wood"));
        Assert.Empty(Entries(text, "Ores"));
    }

    [Fact]
    public void An_item_without_a_category_can_get_one_and_lose_it()
    {
        var text = Edit(File, e => e.Move(Palm, null, "Ores"));
        Assert.Equal(["iron_bar", "Wood_Palm"], Entries(text, "Ores"));
        Assert.Equal(["iron_bar"], Entries(Edit(text, e => e.Move(Palm, "Ores", null)), "Ores"));
    }

    [Fact]
    public void An_item_without_a_name_is_written_by_its_id() =>
        Assert.Equal(["4"], Entries(Edit(File, e => e.Move(Nameless, null, "All")), "All"));

    [Fact]
    public void An_item_held_by_a_pattern_is_excluded_and_let_in_again()
    {
        const string patterns = """{"categories": {"Wood": {"items": ["Wood_*"]}, "Ores": {"items": []}}}""";
        var moved = Edit(patterns, e => e.Move(Palm, "Wood", "Ores"));
        Assert.Equal(["Wood_*", "-Wood_Palm"], Entries(moved, "Wood"));
        var back = Edit(moved, e => e.Move(Palm, "Ores", "Wood"));
        Assert.Equal(["Wood_*"], Entries(back, "Wood"));
        Assert.Empty(Entries(back, "Ores"));
    }

    [Fact]
    public void Moving_an_item_held_twice_leaves_it_in_one_category()
    {
        const string twice = """{"categories": {"A": {"items": ["Wood_Logs", "1"]}, "B": {"items": ["Wood_Logs"]}}}""";
        var text = Edit(twice, e => e.Move(Logs, "A", "B"));
        Assert.Empty(Entries(text, "A"));
        Assert.Equal(["Wood_Logs"], Entries(text, "B"));
    }

    [Theory]
    [InlineData("Wood")]
    [InlineData(null)]
    public void A_move_from_where_the_item_is_not_is_refused(string? from) =>
        Refused("changed", e => e.Move(Iron, from, "All"));

    [Fact]
    public void A_move_to_a_category_that_is_gone_is_refused() => Refused("unknown_category", e => e.Move(Iron, "Ores", "Gone"));

    [Fact]
    public void The_other_keys_and_the_order_stay()
    {
        var file = JsonNode.Parse(Edit(File, e => e.Rename("Wood", "Bûches")))!.AsObject();
        Assert.Equal(["_readme", "categories", "other"], file.Select(p => p.Key));
        Assert.Equal(["Bûches", "Ores", "All"], file["categories"]!.AsObject().Select(p => p.Key));
        Assert.Equal("planks", (string?)file["categories"]!["Bûches"]!["words"]![0]);
    }

    [Fact]
    public void Accents_are_written_as_they_are() => Assert.Contains("\"Épices\"", Edit(File, e => e.Add("  Épices ")));

    [Fact]
    public void A_new_category_is_empty_and_comes_last()
    {
        var set = CategorySet.Read(Edit(File, e => e.Add("Food")), Items);
        Assert.Equal(["Wood", "Ores", "All", "Food"], set.Names);
    }

    [Theory]
    [InlineData("  ", "name_required")]
    [InlineData("wóod", "name_taken")]
    [InlineData("&&", "name_invalid")]
    [InlineData("a\nb", "name_invalid")]
    [InlineData("1234567890123456789012345678901234567890123456789012345678901", "name_invalid")]
    public void A_bad_name_is_refused(string name, string code)
    {
        Refused(code, e => e.Add(name));
        Refused(code, e => e.Rename("Ores", name));
    }

    [Fact]
    public void A_category_can_change_the_case_of_its_own_name() =>
        Assert.Equal(["WOOD", "Ores", "All"], CategorySet.Read(Edit(File, e => e.Rename("Wood", "WOOD")), Items).Names);

    [Fact]
    public void Deleting_a_category_leaves_its_items_without_one()
    {
        var set = CategorySet.Read(Edit(File, e => e.Delete("Wood")), Items);
        Assert.Equal(["Ores", "All"], set.Names);
        Assert.False(set.IsCategorised(Logs.Id));
        Refused("unknown_category", e => e.Delete("Gone"));
    }

    [Fact]
    public void Words_are_trimmed_and_kept_once()
    {
        var text = Edit(File, e => e.SetWords("All", [" bûches ", "", "BUCHES", "planche"]));
        Assert.Equal(["bûches", "planche"], JsonNode.Parse(text)!["categories"]!["All"]!["words"]!.AsArray().Select(w => (string?)w));
        Refused("unknown_category", e => e.SetWords("Gone", []));
        Refused("name_invalid", e => e.SetWords("All", [new string('a', 61)]));
    }

    [Fact]
    public void A_file_that_cannot_be_read_is_not_edited() =>
        Assert.Throws<CategoryFileException>(() => Edit("""{"categories": 3}""", e => e.Add("Food")));

    private static string Edit(string file, Action<CategoryEdit> change)
    {
        var edit = new CategoryEdit(file, Items);
        change(edit);
        return edit.ToString();
    }

    private static void Refused(string code, Action<CategoryEdit> change) =>
        Assert.Equal(code, Assert.Throws<EditException>(() => Edit(File, change)).Code);

    private static IEnumerable<string?> Entries(string file, string category) =>
        JsonNode.Parse(file)!["categories"]![category]!["items"]!.AsArray().Select(i => (string?)i);
}
