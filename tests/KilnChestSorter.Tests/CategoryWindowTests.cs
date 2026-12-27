using System.Text.Json;
using Kiln;
using KilnChestSorter.InGame;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class CategoryWindowTests : IAsyncDisposable
{
    private static readonly ServerUiViewer Ann = new(new EntityId(1), "Ann", 0, 0, false);
    private static readonly ServerUiViewer Bob = new(new EntityId(2), "Bob", 0, 0, false);
    private static readonly ServerUiViewer Eve = new(new EntityId(3), "Eve", 0, 0, false);   // may only look

    private readonly string _folder = Directory.CreateTempSubdirectory("category-window-").FullName;
    private readonly List<string> _log = [];
    private readonly CategoryStore _store;
    private readonly ItemNames _names;
    private readonly CategoryWindow _window;
    private int _changes;
    private IReadOnlyList<ItemName> _items = [new(1, "Wood_Logs", "Wood Logs"), new(2, "Bread_Flat", "Flat Bread"), new(3, "Bread_Corn", "Corn Bread")];
    private string _file = """{"categories": {"Bois": {"items": ["Wood_Logs"]}, "Nourriture": {"items": ["Bread_Flat"]}}}""";

    public CategoryWindowTests()
    {
        _store = new CategoryStore(Own, "none", """{"categories": {}}""", () => _items, _ => { }, _ => { });
        _names = new ItemNames(Path.Combine(_folder, "names"), _ => Task.FromResult("""{"names": {"items": {"2": "Pain plat", "3": "Pain de maïs"}}}"""), () => true, _ => { });
        _window = new CategoryWindow(_store, _names, viewer => viewer == Bob ? "en-us" : "fr-fr", viewer => viewer != Eve, () => _changes++, _log.Add);
    }

    private string Own => Path.Combine(_folder, "categories.json");

    public async ValueTask DisposeAsync()
    {
        await _names.Load("fr-fr");   // the first screen starts it: its file must be there before the folder goes
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void The_window_opens_on_its_first_screen()
    {
        Start();
        Assert.Equal(["manage", "browse", "change-item"], Buttons(Ann));
        Assert.Equal("Chercher ou changer un objet", _window.Page(Ann).Rows.OfType<ServerButtonRow>().Last().Label);
        Assert.Equal("Find or change an item", _window.Page(Bob).Rows.OfType<ServerButtonRow>().Last().Label);
    }

    [Fact]
    public async Task Who_may_only_look_finds_items_and_cannot_change_them()
    {
        Start();
        Assert.Equal(["browse", "change-item"], Buttons(Eve));
        Assert.Equal("Chercher un objet", _window.Page(Eve).Rows.OfType<ServerButtonRow>().Last().Label);
        Assert.StartsWith("Find", _window.Page(Bob).Rows.OfType<ServerButtonRow>().Last().Label);   // who may change it finds it there too
        await Press(Eve, "change-item");
        Assert.Equal("Chercher un objet", _window.Page(Eve).Rows.OfType<ServerTextRow>().First().Text);
        await Press(Eve, "find", ("item", "plat"));
        Assert.Equal(["Pain plat (Nourriture)"], Results(Eve));
        Assert.Equal(["back", "find"], Buttons(Eve));
    }

    // The page has no such button for them, but a changed game could send its press all the same.
    [Theory]
    [InlineData("manage")]
    [InlineData("save")]
    [InlineData("create")]
    [InlineData("rename")]
    [InlineData("delete")]
    public async Task A_press_that_changes_something_needs_the_right(string button)
    {
        Start();
        var refused = await _window.Press(Eve, button, _ => "1");
        Assert.Equal(ServerUiReply.Refuse("Lecture seule : seul un administrateur peut faire des changements."), refused);
        Assert.Equal(["browse", "change-item"], Buttons(Eve));
        Assert.Equal(["Bois", "Nourriture"], _store.Current.Names);
        Assert.Equal(0, _changes);
    }

    [Fact]
    public async Task A_category_shows_what_it_holds_and_its_words()
    {
        _file = """{"categories": {"Nourriture": {"words": ["plats", "repas"], "items": ["Bread_*", "77"]}, "Bois": {}}}""";
        Start();
        await Press(Eve, "browse");
        Assert.Equal(["back", "see"], Buttons(Eve));
        // Not the word of the find window, where it makes chests glow.
        Assert.Equal("Voir une catégorie", _window.Page(Eve).Rows.OfType<ServerButtonRow>().Single(r => r.Id == "see").Label);
        Assert.True((await Press(Eve, "see", ("category", "Nourriture (3)"))).Ok);
        Assert.Equal("Nourriture (3)", Chosen(Eve, "category"));
        var texts = _window.Page(Eve).Rows.OfType<ServerTextRow>().Select(r => r.Text).ToList();
        Assert.Contains("Pain de maïs, Pain plat", texts);
        Assert.Contains(texts, t => t.Contains("plats, repas"));
        await Press(Eve, "see", ("category", "Bois (0)"));
        Assert.Contains("Aucun objet.", _window.Page(Eve).Rows.OfType<ServerTextRow>().Select(r => r.Text));
    }

    [Fact]
    public async Task A_huge_category_fits_in_a_page()
    {
        _items = [.. Enumerable.Range(1, 3000).Select(i => new ItemName((uint)i, $"Stone_{i}", $"石のアイテム {i:0000}"))];
        _file = """{"categories": {"Pierre": {"items": ["Stone_*"]}}}""";
        Start();
        await Press(Bob, "browse");
        await Press(Bob, "see", ("category", "Pierre (3000)"));
        var page = _window.Page(Bob);
        Assert.InRange(JsonSerializer.SerializeToUtf8Bytes(page.Rows.OfType<ServerTextRow>()).Length, 1000, 30 * 1024);
        Assert.All(page.Rows.OfType<ServerTextRow>(), r => Assert.InRange(r.Text.Length, 1, 2048));
        Assert.EndsWith("…", page.Rows.OfType<ServerTextRow>().Last().Text);
    }

    [Fact]
    public async Task An_item_is_found_with_its_category()
    {
        Start();
        await Press(Ann, "change-item");
        Assert.Equal(["back", "find"], Buttons(Ann));
        Assert.True((await Press(Ann, "find", ("item", "pain"))).Ok);
        Assert.Equal(["Pain de maïs (Sans catégorie)", "Pain plat (Nourriture)"], Results(Ann));
        Assert.Equal(["back", "find", "save"], Buttons(Ann));
        Assert.Equal("pain", _window.Page(Ann).Rows.OfType<ServerFieldRow>().Single().Value);
    }

    [Fact]
    public async Task Each_player_has_a_screen_and_a_language()
    {
        Start();
        await Press(Ann, "change-item");
        Assert.Equal(["manage", "browse", "change-item"], Buttons(Bob));
        await Press(Bob, "change-item");
        await Press(Bob, "find", ("item", "bread"));
        Assert.Equal(["Corn Bread (No category)", "Flat Bread (Nourriture)"], Results(Bob));
        Assert.Empty(_window.Page(Ann).Rows.OfType<ServerChoiceRow>());
    }

    [Fact]
    public async Task Back_and_leaving_the_server_lead_to_the_first_screen()
    {
        Start();
        await Press(Ann, "change-item");
        await Press(Ann, "back");
        Assert.Equal(["manage", "browse", "change-item"], Buttons(Ann));
        await Press(Ann, "change-item");
        _window.Left(Ann.Player);
        Assert.Equal(["manage", "browse", "change-item"], Buttons(Ann));
    }

    [Fact]
    public async Task A_search_without_a_name_or_a_result_says_so()
    {
        Start();
        await Press(Ann, "change-item");
        Assert.Equal(ServerUiReply.Refuse("Donnez un nom."), await Press(Ann, "find", ("item", " ")));
        Assert.Equal(ServerUiReply.Refuse("Aucun objet."), await Press(Ann, "find", ("item", "xyz")));
        Assert.Empty(_window.Page(Ann).Rows.OfType<ServerChoiceRow>());
    }

    [Fact]
    public async Task Too_many_results_are_cut_and_counted()
    {
        _items = [.. Enumerable.Range(1, 100).Select(i => new ItemName((uint)i, $"Stone_{i}", $"Stone {i}"))];
        _file = """{"categories": {}}""";
        Start();
        await Press(Bob, "change-item");
        await Press(Bob, "find", ("item", "stone"));
        Assert.Equal(61, Results(Bob).Count(l => l != "—"));
        Assert.Contains(_window.Page(Bob).Rows.OfType<ServerTextRow>(), r => r.Text.Contains("100") && r.Text.Contains("61"));
    }

    // Kiln sends a page as JSON, where a letter outside ASCII takes six bytes.
    [Fact]
    public async Task Long_names_in_any_script_fit_in_a_page()
    {
        _items = [.. Enumerable.Range(1, 100).Select(i => new ItemName((uint)i, $"Stone_{i}", new string('石', 200)))];
        _file = JsonSerializer.Serialize(new { categories = new Dictionary<string, object> { [new string('類', 200)] = new { items = new[] { "Stone_*" } } } });
        Start();
        await Press(Bob, "change-item");
        await Press(Bob, "find", ("item", "stone"));
        var page = _window.Page(Bob);
        Assert.NotEmpty(Options(Bob, "to"));
        Assert.InRange(JsonSerializer.SerializeToUtf8Bytes(page.Rows.Cast<object>()).Length, 1, 30 * 1024);
        Assert.NotEmpty(Results(Bob));
        Assert.All(Results(Bob), label => Assert.InRange(label.Length, 1, 128));
    }

    [Fact]
    public async Task Nothing_is_offered_before_the_game_has_its_items()
    {
        _items = [];
        Start();
        await Press(Ann, "change-item");
        Assert.Equal(ServerUiReply.Refuse("Le serveur n'a pas encore chargé ses objets. Réessayez dans quelques secondes."), await Press(Ann, "find", ("item", "pain")));
    }

    [Fact]
    public async Task An_item_gets_another_category()
    {
        await Search("pain");
        Assert.Equal(["Choisir…", "Sans catégorie", "Bois", "Nourriture"], Options(Ann, "to"));
        Assert.Equal(ServerUiReply.Done("Enregistré."), await Save("Pain plat (Nourriture)", "Bois"));
        Assert.Equal(["Pain de maïs (Sans catégorie)", "Pain plat (Bois)"], Results(Ann));
        Assert.Equal("Pain plat (Bois)", Chosen(Ann, "found"));   // the item stays chosen, the category has to be chosen again
        Assert.Equal("Choisir…", Chosen(Ann, "to"));
        Assert.Equal(["Bois"], Holders(2));
        Assert.Equal(1, _changes);
        Assert.Equal("Ann in game: Bread_Flat from \"Nourriture\" to \"Bois\"", Assert.Single(_log));
        Assert.Single(_store.Backups());
    }

    [Fact]
    public async Task An_item_leaves_its_category_and_another_gets_its_first()
    {
        await Search("pain");
        Assert.True((await Save("Pain plat (Nourriture)", "Sans catégorie")).Ok);
        Assert.Empty(Holders(2));
        Assert.True((await Save("Pain de maïs (Sans catégorie)", "Nourriture")).Ok);
        Assert.Equal(["Nourriture"], Holders(3));
    }

    [Fact]
    public async Task An_item_in_two_categories_ends_in_one()
    {
        _file = """{"categories": {"Bois": {"items": ["Bread_Flat"]}, "Nourriture": {"items": ["Bread_Flat"]}}}""";
        await Search("plat");
        Assert.True((await Save("Pain plat (Bois, Nourriture)", "Nourriture")).Ok);
        Assert.Equal(["Nourriture"], Holders(2));
    }

    [Fact]
    public async Task Nothing_is_saved_without_a_category()
    {
        await Search("pain");
        Assert.Equal(ServerUiReply.Refuse("Choisissez une catégorie."), await Save("Pain plat (Nourriture)", "Choisir…"));
        Assert.Equal(["Nourriture"], Holders(2));
        Assert.Equal(0, _changes);
    }

    [Fact]
    public async Task A_change_made_meanwhile_is_not_undone()
    {
        await Search("pain");
        var press = Prepare(Ann, "save", ("found", "Pain plat (Nourriture)"), ("to", "Sans catégorie"));
        _store.Change(edit => edit.Move(_items[1], "Nourriture", "Bois"));
        var reply = await press();
        Assert.False(reply.Ok);
        Assert.StartsWith("Cet objet a été déplacé entre-temps.", reply.Message);
        Assert.Equal(["Bois"], Holders(2));
        Assert.Contains("Pain plat (Bois)", Results(Ann));
    }

    [Fact]
    public async Task A_category_renamed_meanwhile_is_not_mistaken_for_another()
    {
        await Search("pain");
        var press = Prepare(Ann, "save", ("found", "Pain plat (Nourriture)"), ("to", "Bois"));
        _store.Change(edit => edit.Delete("Bois"));
        Assert.Equal(ServerUiReply.Refuse("Cette catégorie n'existe plus."), await press());
        Assert.Equal(["Nourriture"], Holders(2));
    }

    [Fact]
    public async Task A_file_that_cannot_be_written_is_told()
    {
        await Search("pain");
        var press = Prepare(Ann, "save", ("found", "Pain plat (Nourriture)"), ("to", "Bois"));
        Directory.CreateDirectory(Own + ".tmp");   // where the new text is written first
        var reply = await press();
        Assert.False(reply.Ok);
        Assert.StartsWith("Cela n'a pas fonctionné", reply.Message);
        Assert.Equal(["Nourriture"], Holders(2));
    }

    [Fact]
    public async Task A_category_is_created()
    {
        await Manage();
        Assert.Equal(["back", "delete", "rename", "create"], Buttons(Ann));
        Assert.Equal(["Bois (1)", "Nourriture (1)"], Options(Ann, "category"));
        Assert.Equal(ServerUiReply.Done("Enregistré."), await Press(Ann, "create", ("name", " Gemmes ")));
        Assert.Equal(["Bois", "Nourriture", "Gemmes"], _store.Current.Names);
        Assert.Equal("Gemmes (0)", Chosen(Ann, "category"));
        Assert.Equal("", _window.Page(Ann).Rows.OfType<ServerFieldRow>().Single().Value);
        Assert.Equal(1, _changes);
        Assert.Equal("Ann in game: category \"Gemmes\" created", Assert.Single(_log));
    }

    [Fact]
    public async Task A_category_is_renamed_and_keeps_its_items()
    {
        await Manage();
        Assert.True((await Prepare(Ann, "rename", ("category", "Bois (1)"), ("name", "Rondins"))()).Ok);
        Assert.Equal(["Rondins", "Nourriture"], _store.Current.Names);
        Assert.Equal(["Rondins"], Holders(1));
        Assert.Equal("Rondins (1)", Chosen(Ann, "category"));
        Assert.Equal("Ann in game: category \"Bois\" renamed to \"Rondins\"", Assert.Single(_log));
    }

    [Fact]
    public async Task A_category_is_deleted_after_a_question()
    {
        await Manage();
        var button = _window.Page(Ann).Rows.OfType<ServerButtonRow>().Single(b => b.Id == "delete");
        Assert.True(button.Danger);
        Assert.NotNull(button.Confirm);
        Assert.Equal(ServerUiReply.Done("Catégorie supprimée : Bois. Objets maintenant sans catégorie : 1."), await Prepare(Ann, "delete", ("category", "Bois (1)"))());
        Assert.Equal(["Nourriture"], _store.Current.Names);
        Assert.Equal("Ann in game: category \"Bois\" deleted, items without a category now: 1", Assert.Single(_log));
    }

    [Theory]
    [InlineData("", "Donnez un nom.")]
    [InlineData("nourritures", null)]
    [InlineData("NOURRITURE", "Une autre catégorie porte déjà ce nom.")]
    public async Task A_name_is_checked_and_stays_to_be_corrected(string name, string? refusal)
    {
        await Manage();
        var reply = await Press(Ann, "create", ("name", name));
        Assert.Equal(refusal, reply.Ok ? null : reply.Message);
        if (refusal != null) Assert.Equal(name, _window.Page(Ann).Rows.OfType<ServerFieldRow>().Single().Value);
    }

    [Fact]
    public async Task The_first_category_can_be_created()
    {
        _file = """{"categories": {}}""";
        await Manage();
        Assert.Equal(["back", "create"], Buttons(Ann));
        Assert.True((await Press(Ann, "create", ("name", "Bois"))).Ok);
        Assert.Equal(["Bois"], _store.Current.Names);
    }

    [Fact]
    public async Task Categories_that_do_not_fit_are_left_to_the_panel()
    {
        _file = JsonSerializer.Serialize(new { categories = Enumerable.Range(1, 80).ToDictionary(i => $"Sorte {i}", _ => new { }) });
        await Manage();
        Assert.Equal(64, Options(Ann, "category").Count);
        Assert.Equal("Sorte 1 (0)", Options(Ann, "category")[0]);
        Assert.Contains(_window.Page(Ann).Rows.OfType<ServerTextRow>(), r => r.Text.Contains("80") && r.Text.Contains("Kilnwarden"));
        await Press(Ann, "back");
        await Press(Ann, "change-item");
        await Press(Ann, "find", ("item", "pain"));
        Assert.Equal(64, Options(Ann, "to").Count);
        Assert.Contains(_window.Page(Ann).Rows.OfType<ServerTextRow>(), r => r.Text.Contains("80") && r.Text.Contains("Kilnwarden"));
    }

    // Written by hand, a file may hold names the page would not accept.
    [Fact]
    public async Task A_category_with_a_very_long_name_can_be_chosen()
    {
        var name = new string('b', 200);
        _file = JsonSerializer.Serialize(new { categories = new Dictionary<string, object> { [name] = new { }, ["Nourriture"] = new { items = new[] { "Bread_Flat" } } } });
        await Search("plat");
        Assert.True((await Save("Pain plat (Nourriture)", Options(Ann, "to")[2])).Ok);
        Assert.Equal([name], Holders(2));
    }

    [Fact]
    public async Task Categories_are_in_alphabetical_order()
    {
        _file = """{"categories": {"Outils": {}, "Épicerie": {}, "Fruits": {}, "bois": {}}}""";
        await Manage();
        Assert.Equal(["bois (0)", "Épicerie (0)", "Fruits (0)", "Outils (0)"], Options(Ann, "category"));
        Assert.True((await Press(Ann, "delete", ("category", "Fruits (0)"))).Ok);
        Assert.Equal(["Outils", "Épicerie", "bois"], _store.Current.Names);   // the file keeps its own order
        await Press(Ann, "back");
        await Press(Ann, "change-item");
        await Press(Ann, "find", ("item", "pain"));
        Assert.Equal(["Choisir…", "Sans catégorie", "bois", "Épicerie", "Outils"], Options(Ann, "to"));
    }

    // Kiln 0.2.0-dev.33.36 cannot scroll a long list to its very end: up to one pixel is missing for each row.
    [Theory]
    [InlineData(12, 0)]
    [InlineData(32, 2)]
    [InlineData(61, 3)]
    public async Task A_long_list_ends_with_rows_nobody_needs(int count, int spare)
    {
        _items = [.. Enumerable.Range(1, count).Select(i => new ItemName((uint)(100 + i), $"Stone_{i:00}", $"Stone {i:00}"))];
        _file = JsonSerializer.Serialize(new { categories = Enumerable.Range(1, count).ToDictionary(i => $"Sorte {i:00}", _ => new { }) });
        await Manage();
        Assert.Equal(count + spare, Options(Ann, "category").Count);
        Assert.Equal(spare, Options(Ann, "category").Count(l => l == "—"));
        if (spare > 0) Assert.Equal("—", Options(Ann, "category")[^1]);
        await Press(Ann, "back");
        await Press(Ann, "change-item");
        await Press(Ann, "find", ("item", "stone"));
        Assert.Equal(spare, Options(Ann, "found").Count(l => l == "—"));
        Assert.Equal($"Stone {count:00} (Sans catégorie)", Options(Ann, "found")[^(spare + 1)]);
    }

    [Fact]
    public async Task A_row_nobody_needs_is_not_a_choice()
    {
        _items = [.. Enumerable.Range(1, 30).Select(i => new ItemName((uint)i, $"Stone_{i:00}", $"Stone {i:00}"))];
        _file = JsonSerializer.Serialize(new { categories = Enumerable.Range(1, 30).ToDictionary(i => $"Sorte {i:00}", _ => new { }) });
        await Search("stone");
        var spare = Choice(Ann, "found").Options[^1].Value;
        var (found, to) = (RowId("found"), RowId("to"));
        Assert.Equal(ServerUiReply.Refuse("Choisissez un objet."), await _window.Press(Ann, "save", id => id == found ? spare : "0"));
        Assert.Equal(ServerUiReply.Refuse("Choisissez une catégorie."), await _window.Press(Ann, "save", id => id == found ? "1" : id == to ? spare : null));
        await Press(Ann, "back");
        await Press(Ann, "manage");
        Assert.Equal(ServerUiReply.Refuse("Choisissez une catégorie."), await _window.Press(Ann, "delete", _ => spare));
        Assert.Equal(30, _store.Current.Names.Count);
    }

    // A player's game keeps what was typed or chosen in a row as long as the row has the same id and starting value.
    [Fact]
    public async Task What_was_done_is_not_left_in_the_page()
    {
        await Search("pain");
        var (item, to, found) = (RowId("item"), RowId("to"), RowId("found"));
        await Save("Pain plat (Nourriture)", "Choisir…");
        Assert.Equal((item, to, found), (RowId("item"), RowId("to"), RowId("found")));   // refused: everything stays to be corrected
        await Save("Pain plat (Nourriture)", "Bois");
        Assert.NotEqual(to, RowId("to"));
        found = RowId("found");
        await Press(Ann, "find", ("item", "plat"));
        Assert.NotEqual(found, RowId("found"));
        await Press(Ann, "back");
        await Press(Ann, "manage");
        var name = RowId("name");
        await Press(Ann, "create", ("name", "bois"));
        Assert.Equal(name, RowId("name"));
        await Press(Ann, "create", ("name", "Gemmes"));
        Assert.NotEqual(name, RowId("name"));
    }

    private async Task Search(string query)
    {
        Start();
        await Press(Ann, "change-item");
        await Press(Ann, "find", ("item", query));
    }

    private async Task Manage()
    {
        Start();
        await Press(Ann, "manage");
    }

    private ValueTask<ServerUiReply> Save(string item, string category) => Prepare(Ann, "save", ("found", item), ("to", category))();

    /// <summary>What a press sends, taken from the page as it is now: a choice is given by its label.</summary>
    private Func<ValueTask<ServerUiReply>> Prepare(ServerUiViewer viewer, string button, params (string Row, string Text)[] sent)
    {
        var rows = _window.Page(viewer).Rows;
        var ids = sent.ToDictionary(s => s.Row, s => rows.Single(r => IsRow(r, s.Row)).Id);
        Assert.Equal(rows.OfType<ServerButtonRow>().Single(b => b.Id == button).Sends.Order(), ids.Values.Order());
        var values = sent.ToDictionary(s => ids[s.Row], s => rows.Single(r => IsRow(r, s.Row)) is ServerChoiceRow choice ? choice.Options.Single(o => o.Label == s.Text).Value : s.Text);
        return () => _window.Press(viewer, button, values.GetValueOrDefault);
    }

    private List<string> Holders(uint item) => [.. _store.Current.Names.Where(n => _store.Current.Contains(n, item))];

    private ServerChoiceRow Choice(ServerUiViewer viewer, string id) => _window.Page(viewer).Rows.OfType<ServerChoiceRow>().Single(r => IsRow(r, id));

    // Rows that start afresh have a number after their name.
    private static bool IsRow(ServerRow row, string id) => row.Id == id || (row.Id.StartsWith(id + "-", StringComparison.Ordinal) && int.TryParse(row.Id[(id.Length + 1)..], out _));

    private string RowId(string id) => _window.Page(Ann).Rows.Single(r => IsRow(r, id)).Id;

    private List<string> Options(ServerUiViewer viewer, string id) => [.. Choice(viewer, id).Options.Select(o => o.Label)];

    private string Chosen(ServerUiViewer viewer, string id) => Choice(viewer, id) is var row && row.Value == null ? row.Options[0].Label : row.Options.Single(o => o.Value == row.Value).Label;

    private void Start()
    {
        File.WriteAllText(Own, _file);
        _store.Start();
    }

    private ValueTask<ServerUiReply> Press(ServerUiViewer viewer, string button, params (string Row, string Value)[] sent) => Prepare(viewer, button, sent)();

    private List<string> Buttons(ServerUiViewer viewer) => [.. _window.Page(viewer).Rows.OfType<ServerButtonRow>().Select(b => b.Id)];

    private List<string> Results(ServerUiViewer viewer) => Options(viewer, "found");
}
