using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Kiln;
using KilnChestSorter.Logic;
using Texts = KilnChestSorter.Logic.Texts;

namespace KilnChestSorter.InGame;

/// <summary>The window in Kiln menu > Server that shows the categories, and edits them for who may. Kiln draws every button of a page together at its
/// bottom, so each task has a screen of its own.</summary>
/// <param name="store">The categories.</param>
/// <param name="names">The translated item names.</param>
/// <param name="language">The language of a player's game.</param>
/// <param name="mayEdit">True for a player who may change the categories; the others only look.</param>
/// <param name="changed">Called after a change, on any thread.</param>
/// <param name="info">Takes a line for the log.</param>
public sealed class CategoryWindow(CategoryStore store, ItemNames names, Func<ServerUiViewer, string> language,
    Func<ServerUiViewer, bool> mayEdit, Action changed, Action<string> info)
{
    // Kiln's limits: 64 options, 128 characters each, and 32 KiB for the page, texts included.
    private const int MaxOptions = 64;
    private const int MaxMessage = 512;
    private const int MaxItem = 80;
    private const int MaxCategory = 40;
    private const int FoundBytes = 16 * 1024;
    private const int CategoryBytes = 8 * 1024;
    private const int ContentBytes = 14 * 1024;
    private const int MaxText = 2000;

    // Values of the category list of an item; a category has its place in View.Names.
    private const string NotChosen = "choose";
    private const string NoCategory = "none";

    // Kiln 0.2.0-dev.33.36 leaves up to a pixel of each row out of the height a list scrolls: the last rows of a long one
    // stay under its edge. So a list that may scroll ends with rows nobody needs, one for 25 (a row is 25 pixels or more).
    private const string Spare = "spare";
    private const int NeverScrolls = 12;
    private const int RowsPerSpare = 25;
    private const int MaxSpare = 3;

    private readonly ConcurrentDictionary<EntityId, View> _views = new();

    private enum Screen
    {
        Home,
        Item,
        Categories,
        Browse,
    }

    /// <summary>The page a player sees now.</summary>
    public ServerPage Page(ServerUiViewer viewer)
    {
        var code = language(viewer);
        var texts = Texts.In(code);
        var view = _views.GetValueOrDefault(viewer.Player) ?? new View();
        view.Names = [.. store.Current.Names.OrderBy(Words.Fold, StringComparer.Ordinal)];
        var edits = mayEdit(viewer);
        if (view.Screen == Screen.Item) return ItemPage(view, texts, edits);
        if (view.Screen == Screen.Browse) return BrowsePage(view, texts);
        if (view.Screen == Screen.Categories) return CategoriesPage(view, texts);
        _ = names.Load(code);   // there before the first search
        var rows = new List<ServerRow> { new ServerTextRow { Id = "about", Text = texts["page.description"], Style = ServerTextStyle.Muted } };
        if (edits) rows.Add(new ServerButtonRow { Id = "manage", Label = texts["game.manage"] });
        rows.Add(new ServerButtonRow { Id = "browse", Label = texts["game.browse"] });
        rows.Add(new ServerButtonRow { Id = "change-item", Label = ItemTitle(texts, edits) });
        return new ServerPage(rows);
    }

    /// <summary>A player pressed a button.</summary>
    /// <param name="viewer">The player.</param>
    /// <param name="button">The button's id.</param>
    /// <param name="value">The values the button sent, by row.</param>
    public async ValueTask<ServerUiReply> Press(ServerUiViewer viewer, string button, Func<string, string?> value)
    {
        var code = language(viewer);
        var texts = Texts.In(code);
        if (button is "manage" or "save" or "create" or "rename" or "delete" && !mayEdit(viewer)) return ServerUiReply.Refuse(texts["page.read_only"]);
        var view = _views.GetOrAdd(viewer.Player, _ => new View());
        try
        {
            switch (button)
            {
                case "change-item":
                    view.Screen = Screen.Item;
                    return ServerUiReply.Done();
                case "manage":
                    view.Screen = Screen.Categories;
                    return ServerUiReply.Done();
                case "browse":
                    (view.Screen, view.Category) = (Screen.Browse, null);
                    return ServerUiReply.Done();
                case "see":
                    view.Category = Shown(view, value(view.Row("category")));
                    view.Content = await Content(view.Category, code);
                    return ServerUiReply.Done();
                case "back":
                    _views.TryRemove(viewer.Player, out _);
                    return ServerUiReply.Done();
                case "find":
                    await Find(view, code, value("item") ?? "");
                    return ServerUiReply.Done();
                case "save":
                    await Save(viewer, view, value(view.Row("found")), value(view.Row("to")));
                    break;
                case "create":
                    await Create(viewer, view, value(view.Row("name")) ?? "");
                    break;
                case "rename":
                    await Rename(viewer, view, Shown(view, value(view.Row("category"))), value(view.Row("name")) ?? "");
                    break;
                case "delete":
                    var name = Shown(view, value(view.Row("category")));
                    var left = await Delete(viewer, view, name);
                    return ServerUiReply.Done(string.Format(CultureInfo.InvariantCulture, texts["game.deleted"], Cut(name, CategoryEdit.MaxName), left));
            }
            return ServerUiReply.Done(texts["page.saved"]);
        }
        catch (EditException e)
        {
            return ServerUiReply.Refuse(texts["error." + e.Code]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            info($"{viewer.Name} in game: the change could not be written: {e.Message}");
            return ServerUiReply.Refuse(Cut(string.Format(CultureInfo.InvariantCulture, texts["error.failed"], e.Message), MaxMessage));
        }
    }

    /// <summary>A player left: the next visit starts on the first screen.</summary>
    public void Left(EntityId player) => _views.TryRemove(player, out _);

    private async Task Find(View view, string code, string query)
    {
        (view.Query, view.Found, view.Chosen) = (query.Trim(), [], null);
        if (view.Query.Length == 0) throw new EditException("name_required");
        if (store.KnownItems.Count == 0) throw new EditException("not_ready");
        var translated = await names.Load(code);
        view.Found = ItemSearch.Find(store.KnownItems, translated.GetValueOrDefault, view.Query);
        if (view.Found.Count == 0) throw new EditException("no_item");
        view.Round++;
    }

    private async Task<IReadOnlyList<string>> Content(string category, string code)
    {
        var translated = await names.Load(code);
        var set = store.Current;
        return [.. store.KnownItems.Where(i => set.Contains(category, i.Id))
            .Select(i => translated.GetValueOrDefault(i.Id) ?? (i.Shown.Length > 0 ? i.Shown : i.Name)).Distinct().OrderBy(Words.Fold, StringComparer.Ordinal)];
    }

    private async Task Save(ServerUiViewer viewer, View view, string? found, string? to)
    {
        var item = view.Found.FirstOrDefault(f => Id(f.Item) == found).Item ?? throw new EditException("no_item_chosen");
        view.Chosen = found;
        if (to is null or NotChosen || IsSpare(to)) throw new EditException("no_category");
        var from = view.Holders.GetValueOrDefault(item.Id);
        var target = to == NoCategory ? null : Shown(view, to);
        await Change(view, edit => edit.Move(item, from, target));
        info($"{viewer.Name} in game: {(item.Name.Length > 0 ? item.Name : Id(item))} from {Quoted(from)} to {Quoted(target)}");
    }

    private async Task Create(ServerUiViewer viewer, View view, string name)
    {
        view.Name = name;
        await Change(view, edit => edit.Add(name));
        (view.Name, view.Category) = ("", name.Trim());
        info($"{viewer.Name} in game: category {Quoted(view.Category)} created");
    }

    private async Task Rename(ServerUiViewer viewer, View view, string from, string to)
    {
        (view.Name, view.Category) = (to, from);
        await Change(view, edit => edit.Rename(from, to));
        (view.Name, view.Category) = ("", to.Trim());
        info($"{viewer.Name} in game: category {Quoted(from)} renamed to {Quoted(view.Category)}");
    }

    private async Task<int> Delete(ServerUiViewer viewer, View view, string name)
    {
        view.Category = name;
        var held = store.Current.ItemsOf(name);
        await Change(view, edit => edit.Delete(name));
        view.Category = null;
        var left = held.Count(i => !store.Current.IsCategorised(i));
        info($"{viewer.Name} in game: category {Quoted(name)} deleted, items without a category now: {left}");
        return left;
    }

    // The server's tick never waits for the disk.
    private async Task Change(View view, Action<CategoryEdit> change)
    {
        await Task.Run(() => store.Change(change));
        view.Round++;
        changed();
    }

    // The place is the one in the page the player saw: the categories may have changed since.
    private static string Shown(View view, string? place) =>
        IsSpare(place) ? throw new EditException("no_category") :
        int.TryParse(place, NumberStyles.None, CultureInfo.InvariantCulture, out var at) && at < view.Names.Count ? view.Names[at] : throw new EditException("unknown_category");

    private ServerPage ItemPage(View view, IReadOnlyDictionary<string, string> texts, bool edits)
    {
        var rows = new List<ServerRow>
        {
            new ServerTextRow { Id = "title", Text = ItemTitle(texts, edits), Style = ServerTextStyle.Heading },
            new ServerFieldRow { Id = "item", Label = texts["game.item"], Value = view.Query },
        };
        var buttons = new List<ServerRow>
        {
            new ServerButtonRow { Id = "back", Label = texts["game.back"] },
            new ServerButtonRow { Id = "find", Label = texts["game.find"], Sends = ["item"] },
        };
        if (view.Found.Count > 0)
        {
            var set = store.Current;
            view.Holders.Clear();
            var (found, items) = Fit(view.Found.Select(f =>
            {
                var holders = set.Names.Where(n => set.Contains(n, f.Item.Id)).ToList();
                if (holders.Count > 0) view.Holders[f.Item.Id] = holders[0];
                return new ServerChoice(Id(f.Item), $"{Cut(f.Label, MaxItem)} ({Cut(holders.Count > 0 ? string.Join(", ", holders) : texts["page.none"], MaxCategory)})");
            }), FoundBytes);
            rows.Add(new ServerChoiceRow { Id = view.Row("found"), Label = texts["game.found"], Options = found, Value = Offered(found, view.Chosen) });
            if (items < view.Found.Count) rows.Add(Note("more", texts["game.too_many"], view.Found.Count, items));
            if (!edits) return new ServerPage([.. rows, .. buttons]);

            var (categories, shown) = Fit([new(NotChosen, texts["game.choose"]), new(NoCategory, texts["page.none"]), .. view.Names.Select((n, i) => Category(i, n))], CategoryBytes);
            rows.Add(new ServerChoiceRow { Id = view.Row("to"), Label = texts["game.new_category"], Options = categories });
            if (shown - 2 < view.Names.Count) rows.Add(Note("elsewhere", texts["game.elsewhere"], view.Names.Count));
            buttons.Add(new ServerButtonRow { Id = "save", Label = texts["page.save"], Sends = [view.Row("found"), view.Row("to")] });
        }
        return new ServerPage([.. rows, .. buttons]);
    }

    private ServerPage BrowsePage(View view, IReadOnlyDictionary<string, string> texts)
    {
        var rows = new List<ServerRow> { new ServerTextRow { Id = "title", Text = texts["game.browse"], Style = ServerTextStyle.Heading } };
        var buttons = new List<ServerRow> { new ServerButtonRow { Id = "back", Label = texts["game.back"] } };
        if (view.Names.Count > 0)
        {
            AddCategories(rows, view, texts, CategoryBytes);
            buttons.Add(new ServerButtonRow { Id = "see", Label = texts["game.browse"], Sends = [view.Row("category")] });
        }
        if (view.Category is { } category && store.Current is var set && set.Names.Contains(category))
        {
            if (set.WordsOf(category) is { Count: > 0 } words) rows.Add(new ServerTextRow { Id = "words", Text = Cut($"{texts["page.words"]} : {string.Join(", ", words)}", MaxMessage), Style = ServerTextStyle.Muted });
            rows.AddRange(Paragraphs(view.Content).Select((text, i) => new ServerTextRow { Id = $"content-{Place(i)}", Text = text }));
            if (view.Content.Count == 0) rows.Add(Note("empty", texts["page.empty"]));
        }
        return new ServerPage([.. rows, .. buttons]);
    }

    // The names in texts Kiln takes; "…" ends them when the page is full.
    private static IEnumerable<string> Paragraphs(IReadOnlyList<string> content)
    {
        var (text, bytes) = (new StringBuilder(), ContentBytes);
        foreach (var name in content.Select(n => Cut(n, MaxItem)))
        {
            bytes -= JsonSerializer.SerializeToUtf8Bytes(name).Length;
            if (bytes < 0)
            {
                yield return text.Append(", …").ToString();
                yield break;
            }
            if (text.Length + name.Length > MaxText)
            {
                yield return text.Append(',').ToString();
                text.Clear();
            }
            text.Append(text.Length > 0 ? ", " : "").Append(name);
        }
        if (text.Length > 0) yield return text.ToString();
    }

    private void AddCategories(List<ServerRow> rows, View view, IReadOnlyDictionary<string, string> texts, int bytes)
    {
        var set = store.Current;
        var (categories, shown) = Fit(view.Names.Select((n, i) => Category(i, n, $" ({(set.Names.Contains(n) ? set.ItemsOf(n).Count : 0)})")), bytes);
        var chosen = view.Names.ToList().IndexOf(view.Category ?? "");
        rows.Add(new ServerChoiceRow { Id = view.Row("category"), Label = texts["game.category"], Options = categories, Value = Offered(categories, Place(chosen)) });
        if (shown < view.Names.Count) rows.Add(Note("elsewhere", texts["game.elsewhere"], view.Names.Count));
    }

    private static string ItemTitle(IReadOnlyDictionary<string, string> texts, bool edits) => texts[edits ? "game.change_item" : "game.find_item"];

    private ServerPage CategoriesPage(View view, IReadOnlyDictionary<string, string> texts)
    {
        var rows = new List<ServerRow> { new ServerTextRow { Id = "title", Text = texts["game.manage"], Style = ServerTextStyle.Heading } };
        var buttons = new List<ServerRow> { new ServerButtonRow { Id = "back", Label = texts["game.back"] } };
        if (view.Names.Count > 0)
        {
            AddCategories(rows, view, texts, FoundBytes);
            buttons.Add(new ServerButtonRow { Id = "delete", Label = texts["page.delete"], Sends = [view.Row("category")], Danger = true, Confirm = texts["game.delete_confirm"] });
            buttons.Add(new ServerButtonRow { Id = "rename", Label = texts["page.rename"], Sends = [view.Row("category"), view.Row("name")] });
        }
        rows.Add(new ServerFieldRow { Id = view.Row("name"), Label = texts["game.name"], Value = view.Name, MaxBytes = 4 * CategoryEdit.MaxName });
        buttons.Add(new ServerButtonRow { Id = "create", Label = texts["page.create"], Sends = [view.Row("name")] });
        return new ServerPage([.. rows, .. buttons]);
    }

    private static ServerChoice Category(int place, string name, string more = "") => new(Place(place), Cut(name, CategoryEdit.MaxName) + more);

    private static ServerTextRow Note(string id, string text, params object[] values) =>
        new() { Id = id, Text = string.Format(CultureInfo.InvariantCulture, text, values), Style = ServerTextStyle.Muted };

    private static string? Offered(List<ServerChoice> options, string? value) => options.Exists(o => o.Value == value) ? value : null;

    // As many options as Kiln takes, in the size they have on the wire: there a letter outside ASCII takes six bytes.
    private static (List<ServerChoice> Options, int Kept) Fit(IEnumerable<ServerChoice> options, int bytes)
    {
        var fitting = new List<ServerChoice>();
        foreach (var option in options.Take(MaxOptions - MaxSpare))
        {
            bytes -= JsonSerializer.SerializeToUtf8Bytes(option).Length + 1;
            if (bytes < 0) break;
            fitting.Add(option);
        }
        var kept = fitting.Count;
        if (kept > NeverScrolls)
            for (var i = 0; i * RowsPerSpare < kept; i++) fitting.Add(new ServerChoice(Spare + Place(i), "—"));
        return (fitting, kept);
    }

    private static bool IsSpare(string? value) => value?.StartsWith(Spare, StringComparison.Ordinal) == true;

    private static string Cut(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";

    private static string Quoted(string? category) => category == null ? "no category" : $"\"{category}\"";

    private static string Place(int place) => place.ToString(CultureInfo.InvariantCulture);

    private static string Id(ItemName item) => item.Id.ToString(CultureInfo.InvariantCulture);

    private sealed class View
    {
        public Screen Screen { get; set; }

        /// <summary>Goes up when what the player did is done.</summary>
        public int Round { get; set; }

        /// <summary>The id of a row in this round. A player's game keeps what was typed or chosen in a row of the same id.</summary>
        public string Row(string name) => $"{name}-{Round.ToString(CultureInfo.InvariantCulture)}";

        /// <summary>Every category, as the page the player sees has them.</summary>
        public IReadOnlyList<string> Names { get; set; } = [];

        /// <summary>The first category of each found item in that page.</summary>
        public Dictionary<uint, string> Holders { get; } = [];

        public string Query { get; set; } = "";
        public IReadOnlyList<(ItemName Item, string Label)> Found { get; set; } = [];
        public string? Chosen { get; set; }
        public string? Category { get; set; }
        public IReadOnlyList<string> Content { get; set; } = [];
        public string Name { get; set; } = "";
    }
}
