using System.Text.Json.Nodes;
using KilnChestSorter.Logic;
using KilnChestSorter.Panel;
using Kilnwarden.Api;

namespace KilnChestSorter.Tests;

public sealed class CategoryPanelTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("category-panel-").FullName;
    private readonly FakePanel _panel = new();
    private readonly CategoryStore _store;
    private readonly CategoryPanel _category;
    private IReadOnlyList<ItemName> _items = [new(1, "Wood_Logs", "Wood Logs"), new(2, "Iron_Bar", "Iron Bar"), new(3, "VC_Test")];

    public CategoryPanelTests()
    {
        File.WriteAllText(Own, """{"categories": {"Wood": {"words": ["planks"], "items": ["Wood_Logs"]}, "Ores": {"items": []}}}""");
        _store = new CategoryStore(Own, "none", """{"categories": {}}""", () => _items, _ => { }, _ => { });
        _store.Start();
        var names = new ItemNames(Path.Combine(_folder, "names"), _ => Task.FromResult("""{"names": {"items": {"1": "Bûches"}}}"""), () => true, _ => { });
        _category = new CategoryPanel(_panel, "kiln-chest-sorter", _store, names, "fr-fr");
    }

    private string Own => Path.Combine(_folder, "categories.json");

    public void Dispose()
    {
        _category.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task Everyone_sees_the_categories()
    {
        var state = await _panel.Query(WebAdminRole.Viewer, "state");
        Assert.False((bool)state!["canEdit"]!);
        Assert.True((bool)state["ready"]!);
        Assert.Null(state["problem"]);
        Assert.Equal("""[{"name":"Wood","words":["planks"],"items":[1]},{"name":"Ores","words":[],"items":[]}]""", state["categories"]!.ToJsonString());
        Assert.True((bool)(await _panel.Query(WebAdminRole.Admin, "state"))!["canEdit"]!);
    }

    [Fact]
    public async Task Items_have_their_names()
    {
        Assert.Equal("""[[1,"Wood_Logs","Wood Logs"],[2,"Iron_Bar","Iron Bar"],[3,"VC_Test",""]]""",
            (await _panel.Query(WebAdminRole.Viewer, "items"))!.ToJsonString());
        Assert.Equal("Bûches", (string?)(await _panel.Query(WebAdminRole.Viewer, "names", ("language", "fr-fr")))!["1"]);
        Assert.Equal("{}", (await _panel.Query(WebAdminRole.Viewer, "names"))!.ToJsonString());
    }

    [Fact]
    public async Task An_administrator_moves_an_item_and_gets_the_new_state()
    {
        var state = await _panel.Call(WebAdminRole.Admin, "move", new JsonObject { ["item"] = 1, ["from"] = "Wood", ["to"] = "Ores" });
        Assert.Equal("[1]", state!["categories"]![1]!["items"]!.ToJsonString());
        Assert.True(_store.Current.Contains("Ores", 1));
        Assert.Equal(["changed"], _panel.Published);
        Assert.Single(state["backups"]!.AsArray());
    }

    [Fact]
    public async Task An_administrator_manages_the_categories()
    {
        await _panel.Call(WebAdminRole.Admin, "add", new JsonObject { ["name"] = "Food" });
        await _panel.Call(WebAdminRole.Admin, "rename", new JsonObject { ["from"] = "Food", ["to"] = "Meals" });
        await _panel.Call(WebAdminRole.Admin, "words", new JsonObject { ["name"] = "Meals", ["words"] = new JsonArray("soup") });
        await _panel.Call(WebAdminRole.Admin, "delete", new JsonObject { ["name"] = "Ores" });
        Assert.Equal(["Wood", "Meals"], _store.Current.Names);
        Assert.Equal(["soup"], _store.Current.WordsOf("Meals"));
        await _panel.Call(WebAdminRole.Admin, "restore", new JsonObject { ["name"] = _store.Backups()[^1] });
        Assert.Equal(["Wood", "Ores"], _store.Current.Names);
    }

    [Theory]
    [InlineData("move")]
    [InlineData("add")]
    [InlineData("rename")]
    [InlineData("delete")]
    [InlineData("words")]
    [InlineData("restore")]
    public async Task Others_change_nothing(string action)
    {
        var refusal = await Assert.ThrowsAsync<WebAdminRefusal>(() => _panel.Call(WebAdminRole.Moderator, action, []));
        Assert.Equal(403, refusal.Status);
    }

    [Theory]
    [InlineData(1, "Ores", "changed")]
    [InlineData(99, null, "unknown_item")]
    public async Task A_refused_change_says_why(int item, string? from, string code)
    {
        var refusal = await Assert.ThrowsAsync<WebAdminRefusal>(() =>
            _panel.Call(WebAdminRole.Admin, "move", new JsonObject { ["item"] = item, ["from"] = from, ["to"] = "Wood" }));
        Assert.Equal(code, refusal.Code);
        Assert.Equal(code, refusal.Message);   // the page gets the message only
        Assert.Empty(_panel.Published);
    }

    [Fact]
    public async Task A_broken_file_is_shown_with_its_error()
    {
        File.WriteAllText(Own, "{ broken");
        _store.Refresh();
        Assert.NotNull((string?)(await _panel.Query(WebAdminRole.Viewer, "state"))!["problem"]);
        Assert.Equal("{ broken", (string?)await _panel.Query(WebAdminRole.Viewer, "file"));
    }

    [Fact]
    public async Task The_page_knows_when_the_items_are_not_there_yet()
    {
        _items = [];
        _store.Refresh();
        Assert.False((bool)(await _panel.Query(WebAdminRole.Viewer, "state"))!["ready"]!);
    }

    [Fact]
    public void The_page_fits_the_limits_of_the_panel()
    {
        Assert.Equal("Tri des coffres", _panel.Module.Title);
        Assert.Contains("\"fr-fr\"", _panel.Page.Script);
        Assert.InRange(_panel.Page.Script.Length, 1, 512 * 1024);
        Assert.InRange(_panel.Page.Style!.Length, 1, 128 * 1024);
        Assert.Equal(_panel.Module.Permissions[0].Name, _panel.Page.Permission);
    }

    [Fact]
    public void Leaving_the_panel_removes_the_page()
    {
        _category.Dispose();
        Assert.True(_panel.Disposed);
    }
}
