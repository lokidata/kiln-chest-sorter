using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using KilnChestSorter.Logic;
using Kilnwarden.Api;

namespace KilnChestSorter.Panel;

/// <summary>The page in the Kilnwarden web panel that edits the categories. Everything that names a type of Kilnwarden.Api is
/// in this folder, which only runs when the panel is there.</summary>
public sealed class CategoryPanel : IDisposable
{
    private const string View = "chest-sorter.view";
    private const string EditRight = "chest-sorter.edit";
    private const string Changed = "changed";

    private readonly IWebAdminExtension _extension;
    private readonly IWebAdminModule _module;
    private readonly CategoryStore _store;
    private readonly ItemNames _names;

    /// <summary>Adds the page to a running panel.</summary>
    /// <param name="panel">The panel.</param>
    /// <param name="modId">This mod's id.</param>
    /// <param name="store">The categories.</param>
    /// <param name="names">The translated item names.</param>
    /// <param name="language">The language of the page's title in the menu, which is the same for everyone.</param>
    public CategoryPanel(IWebAdmin panel, string modId, CategoryStore store, ItemNames names, string language)
    {
        (_store, _names) = (store, names);
        var texts = Texts.In(language);
        _extension = panel.Attach(modId);
        _module = _extension.RegisterModule(new ModuleDefinition("chest-sorter", texts["page.title"])
        {
            Icon = "package",
            Description = texts["page.description"],
            Permissions =
            [
                new PermissionDefinition(View, "See the chest categories") { DefaultRole = WebAdminRole.Viewer },
                new PermissionDefinition(EditRight, "Change the chest categories") { DefaultRole = WebAdminRole.Admin },
            ],
            Topics = [new TopicDefinition(Changed, View)],
        });

        _module.AddQuery(new QueryDefinition("state", View), context => new(State(context.User)));
        _module.AddQuery(new QueryDefinition("items", View), _ => new(Items()));
        _module.AddQuery(new QueryDefinition("names", View), async context => await Names(context.Parameters.GetValueOrDefault("language", "")));
        _module.AddQuery(new QueryDefinition("file", View), _ => new(JsonValue.Create(_store.Text())));

        Action("move", new() { ["item"] = new JsonObject { ["type"] = "integer", ["minimum"] = 0, ["maximum"] = uint.MaxValue }, ["from"] = Text(200), ["to"] = Text(200) },
            ["item"], (edit, args) => edit.Move(Item(args), Value(args, "from"), Value(args, "to")));
        Action("add", new() { ["name"] = Text(200) }, ["name"], (edit, args) => edit.Add(Value(args, "name")!));
        Action("rename", new() { ["from"] = Text(200), ["to"] = Text(200) }, ["from", "to"], (edit, args) => edit.Rename(Value(args, "from")!, Value(args, "to")!));
        Action("delete", new() { ["name"] = Text(200) }, ["name"], (edit, args) => edit.Delete(Value(args, "name")!));
        Action("words", new() { ["name"] = Text(200), ["words"] = new JsonObject { ["type"] = "array", ["items"] = Text(200) } }, ["name", "words"],
            (edit, args) => edit.SetWords(Value(args, "name")!, [.. args["words"]!.AsArray().Select(w => w!.GetValue<string>())]));
        AddAction("restore", new() { ["name"] = Text(200) }, ["name"], args => _store.Restore(Value(args, "name")!));

        _module.AddPage(new CustomPage("categories", texts["page.title"], Script()) { Permission = View, Icon = "package", Style = Resource("page.css") });
    }

    /// <summary>Adds the page now or when the panel starts, and again after each start of it.</summary>
    /// <returns>Removes the page.</returns>
    public static IDisposable Start(string modId, CategoryStore store, ItemNames names, Func<string> language, out Action changed)
    {
        CategoryPanel? page = null;
        var wait = WebPanel.WhenAvailable(panel =>
        {
            page?.Dispose();
            page = new CategoryPanel(panel, modId, store, names, language());
        });
        changed = () => page?.Tell();
        return new Leave(() =>
        {
            wait.Dispose();
            page?.Dispose();
        });
    }

    /// <summary>Tells the open pages that the categories changed.</summary>
    public void Tell() => _module.Publish(Changed, null);

    /// <summary>Removes the page.</summary>
    public void Dispose() => _extension.Dispose();

    private void Action(string name, JsonObject arguments, string[] required, Action<CategoryEdit, JsonObject> change) =>
        AddAction(name, arguments, required, args => _store.Change(edit => change(edit, args)));

    private void AddAction(string name, JsonObject arguments, string[] required, Action<JsonObject> run)
    {
        var schema = new JsonObject { ["type"] = "object", ["properties"] = arguments, ["required"] = new JsonArray([.. required.Select(r => (JsonNode)r)]) };
        _module.AddAction(new ActionDefinition(name, EditRight) { ArgsSchema = schema }, context =>
        {
            try
            {
                run(context.Args);
            }
            catch (EditException e)
            {
                throw new WebAdminRefusal(409, e.Code, e.Code);
            }
            Tell();
            return new(State(context.User));
        });
    }

    private JsonObject State(WebAdminUser user)
    {
        var set = _store.Current;
        return new JsonObject
        {
            ["ready"] = _store.KnownItems.Count > 0,
            ["problem"] = _store.Problem,
            ["canEdit"] = user.Has(EditRight),
            ["categories"] = new JsonArray([.. set.Names.Select(name => new JsonObject
            {
                ["name"] = name,
                ["words"] = new JsonArray([.. set.WordsOf(name).Select(w => (JsonNode)w)]),
                ["items"] = new JsonArray([.. set.ItemsOf(name).Select(i => (JsonNode)i)]),
            })]),
            ["backups"] = new JsonArray([.. _store.Backups().Select(b => (JsonNode)b)]),
        };
    }

    private JsonArray Items() => new([.. _store.KnownItems.Select(i => new JsonArray(i.Id, i.Name, i.Shown))]);

    private async Task<JsonNode?> Names(string language) => JsonSerializer.SerializeToNode(await _names.Load(language));

    private ItemName Item(JsonObject args)
    {
        var known = uint.TryParse(args["item"]!.ToJsonString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id);
        return (known ? _store.KnownItems.FirstOrDefault(i => i.Id == id) : null) ?? throw new EditException("unknown_item");
    }

    private static string? Value(JsonObject args, string name) => (string?)args[name];

    private static JsonObject Text(int length) => new() { ["type"] = "string", ["maxLength"] = length };

    private static string Script()
    {
        var texts = Languages.All.ToDictionary(l => l, l => Texts.In(l).Where(t => !t.Key.StartsWith("chat.", StringComparison.Ordinal)).ToDictionary());
        return $"const TEXTS = {JsonSerializer.Serialize(texts)};\n{Resource("page.js")}";
    }

    private static string Resource(string name)
    {
        using var stream = typeof(CategoryPanel).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private sealed class Leave(Action leave) : IDisposable
    {
        public void Dispose() => leave();
    }
}
