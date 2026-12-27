#pragma warning disable KILNX033   // the game look of Kiln, still experimental
using System.Globalization;
using Kiln;
using KilnChestSorter.Logic;
using Texts = KilnChestSorter.Logic.Texts;

namespace KilnChestSorter.Find;

/// <summary>The window that finds items and categories: a list on the left, what is chosen on the right.</summary>
internal sealed class FindWindow : IDisposable
{
    private const int ItemsTab = 0;
    private const string CategoryIcon = "icons.crafting.resources";

    private readonly Action<FindWish> _show;
    private readonly UiScreen _screen;
    private readonly UiKit _kit = new();
    private readonly UiScrollList _items = new() { Selected = 0 }, _categories = new() { Selected = 0 }, _content = new();

    // Render thread.
    private readonly FindView _view = new();
    private CategorySet? _set;
    private string _query = "";
    private int _tab;
    private object? _catalogue;
    private Known? _taken;

    private volatile Known _known = new(null, false);

    private sealed record Known(CategorySet? Set, bool IsAnswer);

    /// <param name="show">Takes what the player wants to be shown. Runs on the render thread.</param>
    public FindWindow(Action<FindWish> show)
    {
        _show = show;
        _screen = Ui.Screen(Texts.In(Game.Language)["page.title"], Draw, new UiScreenOptions { Width = 1280, Height = 800, PlacementId = "find", ClassicLook = false });
    }

    public bool IsOpen => _screen.IsOpen;

    public void Toggle() => _screen.Toggle();

    /// <summary>Takes the server's categories. Any thread.</summary>
    /// <param name="set">The categories, null without any.</param>
    /// <param name="isAnswer">False while the server was not asked.</param>
    public void Categories(CategorySet? set, bool isAnswer) => _known = new(set, isAnswer);

    public void Dispose() => _screen.Dispose();

    private void Draw(UiDraw ui)
    {
        Take();
        var texts = Texts.In(Game.Language);
        var k = _kit.Begin(ui);
        var (book, info) = k.Split(k.ContentArea);
        var found = _tab == ItemsTab ? _view.Find(_query) : [];
        Book(ui, k, book, texts, found);
        if (_tab == ItemsTab) Item(ui, k, info, texts, At(found, _items.Selected));
        else Category(ui, k, info, texts, At(_view.CategoryNames, _categories.Selected));
    }

    // What came from other threads since the last frame.
    private void Take()
    {
        if (_known is var known && known != _taken)
        {
            (_taken, _set) = (known, known.Set);
            _view.Categories(_set);
        }
        var revision = (object)(GameItemCatalog.Ready, GameItemCatalog.Revision);
        if (revision.Equals(_catalogue)) return;
        _catalogue = revision;
        var named = GameItemCatalog.Named;
        var labels = new Dictionary<uint, string>();
        foreach (var item in named) labels[item.Id.Value] = item.DisplayName;
        _view.Items([.. named.Select(i => new ItemName(i.Id.Value, i.DebugName ?? "", i.EnglishName ?? i.DisplayName))], labels.GetValueOrDefault);
    }

    private void Book(UiDraw ui, UiKit k, UiRect book, IReadOnlyDictionary<string, string> texts, IReadOnlyList<FoundItem> found)
    {
        k.At(book.X, book.Y);
        if (!ui.BeginGamePanel("##find.book", UiPanelStyle.Book, book.Width / k.Scale, book.Height / k.Scale)) return;
        try
        {
            var count = _tab == ItemsTab ? found.Count : _view.CategoryNames.Count;
            string[] tabs = [texts["find.items"], texts["page.categories"]];
            k.BookHead(book, tabs[_tab], Number(count));
            var (search, list, foot) = k.BookLayout(book);
            ui.PlaceNextWidget(search.X, search.Y, search.X + search.Width, search.Y + k.U(47));
            ui.TabStrip("##find.tabs", tabs, ref _tab);
            if (_tab == ItemsTab)
            {
                ui.PlaceNextWidget(search.X, list.Y, search.X + search.Width, list.Y + search.Height);
                if (ui.SearchField("##find.search", ref _query, texts["page.search"]))
                {
                    _items.Selected = 0;
                    _items.ScrollToTop();
                }
                list = list with { Y = list.Y + search.Height + k.U(10), Height = Math.Max(0, list.Height - search.Height - k.U(10)) };
            }
            var rows = _tab == ItemsTab ? _items : _categories;
            Rows(ui, k, list, "find.list", rows, count, texts["page.empty"], i => _tab == ItemsTab
                ? new UiRowContent { Title = found[i].Label, Trailing = Of(found[i], texts), Icon = Ui.ItemImage(new ItemId(found[i].Id)) }
                : new UiRowContent { Title = _view.CategoryNames[i], Trailing = Number(_view.In(_view.CategoryNames[i]).Count), Icon = Picture(_view.CategoryNames[i]) });
            k.BookFoot(foot, count == 0 ? null : k.RangeText(rows));
        }
        finally
        {
            ui.EndGamePanel();
        }
    }

    private static void Rows(UiDraw ui, UiKit k, UiRect area, string id, UiScrollList list, int count, string empty, Func<int, UiRowContent> row)
    {
        k.At(area.X, area.Y);
        if (ui.BeginChild($"##{id}.rows", area.Width, area.Height, UiChildFlags.NavFlattened,
                UiWindowFlags.NoBackground | UiWindowFlags.NoScrollbar | UiWindowFlags.NoScrollWithMouse))
        {
            if (count == 0) k.EmptyState(area, empty);
            else if (list.Begin(ui, id, count, k.Tokens.Metric(UiMetric.LibraryRow)))
            {
                foreach (var i in list.Visible)
                    if (ui.ListRow($"##{id}.{i}", row(i), new UiWidgetOptions { Selected = i == list.Selected })) list.Selected = i;
                list.End();
            }
        }
        ui.EndChild();
    }

    private void Item(UiDraw ui, UiKit k, UiRect info, IReadOnlyDictionary<string, string> texts, FoundItem? item) => Inspector(ui, k, info, texts, item != null, () =>
    {
        var (x0, x1) = Sides(k, info);
        var y = k.InspectorTop(info, Ui.ItemImage(new ItemId(item!.Id)), texts["game.item"], item.Label);
        if (_set == null) k.Paragraph(x0, y, x1 - x0, NoCategories(texts), GameTextStyle.UiBody, 24, UiToken.Sub, 4, 1.36f);
        else if (item.Categories.Count == 0) k.Pair(x0, x1, y, texts["game.category"], texts["page.none"]);
        foreach (var category in item.Categories) y = Words(k, x0, x1, k.Pair(x0, x1, y, texts["game.category"], category), category, texts);
        if (_set is { } set) Show(k, info, texts, new FindWish(item.Label, chests => ChestFinder.WithItem(chests, item.Id, set)));
    });

    private void Category(UiDraw ui, UiKit k, UiRect info, IReadOnlyDictionary<string, string> texts, string? category) => Inspector(ui, k, info, texts, category != null, () =>
    {
        var (x0, x1) = Sides(k, info);
        var top = Picture(category!) is { } picture
            ? k.InspectorTop(info, picture, texts["game.category"], category!)
            : k.InspectorTop(info, CategoryIcon, texts["game.category"], category!);
        var y = Words(k, x0, x1, top, category!, texts);
        var items = _view.In(category!);
        var bottom = k.InspectorFootBottom(info) - k.ButtonSize(texts["find.show"]).Height - k.U(16);
        Rows(ui, k, new UiRect(x0, y, x1 - x0, Math.Max(k.U(40), bottom - y)), "find.content", _content, items.Count, texts["page.empty"],
            i => new UiRowContent { Title = items[i].Label, Icon = Ui.ItemImage(new ItemId(items[i].Id)) });
        if (_set is { } set) Show(k, info, texts, new FindWish(category!, chests => ChestFinder.OfCategory(chests, category!, set)));
    });

    private void Inspector(UiDraw ui, UiKit k, UiRect info, IReadOnlyDictionary<string, string> texts, bool isChosen, Action draw)
    {
        k.At(info.X, info.Y);
        if (!ui.BeginGamePanel("##find.info", UiPanelStyle.Framed, info.Width / k.Scale, info.Height / k.Scale)) return;
        try
        {
            if (isChosen)
            {
                draw();
                return;
            }
            var (x0, x1) = Sides(k, info);
            var y = k.InspectorTop(info, CategoryIcon, "", texts["page.title"]);
            k.Paragraph(x0, y, x1 - x0, _set == null ? NoCategories(texts) : texts["page.description"], GameTextStyle.UiBody, 24, UiToken.Sub, 4, 1.36f);
        }
        finally
        {
            ui.EndGamePanel();
        }
    }

    // The other words that name a chest of the category.
    private float Words(UiKit k, float x0, float x1, float y, string category, IReadOnlyDictionary<string, string> texts)
    {
        if (_set?.Names.Contains(category) != true || _set.WordsOf(category) is not { Count: > 0 } words) return y;
        return y + k.Paragraph(x0, y + k.U(8), x1 - x0, $"{texts["page.words"]} : {string.Join(", ", words)}", GameTextStyle.UiBody, 21, UiToken.Sub, 3, 1.3f) + k.U(16);
    }

    private void Show(UiKit k, UiRect info, IReadOnlyDictionary<string, string> texts, FindWish wish)
    {
        var (width, height) = k.ButtonSize(texts["find.show"]);
        if (!k.ButtonAt(Sides(k, info).X1 - width, k.InspectorFootBottom(info) - height, $"{texts["find.show"]}##find.show", UiButtonKind.Primary, default)) return;
        _screen.Close();
        _show(wish);
    }

    // A category looks like the first item it holds.
    private UiImage? Picture(string category) => _view.In(category) is [var first, ..] ? Ui.ItemImage(new ItemId(first.Id)) : null;

    private string NoCategories(IReadOnlyDictionary<string, string> texts) => texts[_taken?.IsAnswer == true ? "find.no_server" : "page.loading"];

    private string Of(FoundItem item, IReadOnlyDictionary<string, string> texts) =>
        item.Categories.Count > 0 ? string.Join(", ", item.Categories) : _set == null ? "" : texts["page.none"];

    private static (float X0, float X1) Sides(UiKit k, UiRect info) => (info.X + k.U(35), info.X + info.Width - k.U(35));

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static T? At<T>(IReadOnlyList<T> list, int place) where T : class => place >= 0 && place < list.Count ? list[place] : null;
}
