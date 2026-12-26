using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KilnChestSorter.Logic;

/// <summary>A change that cannot be made: <see cref="Code"/> says why (<c>changed</c>, <c>name_taken</c>...).</summary>
public sealed class EditException(string code) : Exception(code)
{
    /// <summary>The reason, a key of the page's texts.</summary>
    public string Code { get; } = code;
}

/// <summary>Changes to the text of a category file. Everything but the changed categories stays as it is, except comments.</summary>
public sealed class CategoryEdit
{
    /// <summary>The longest category name or word.</summary>
    public const int MaxName = 60;

    private static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
    private static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IReadOnlyList<ItemName> _items;
    private readonly JsonObject _file;

    /// <summary>Starts from the text of a category file.</summary>
    /// <param name="json">The text.</param>
    /// <param name="items">Every item of the game.</param>
    /// <exception cref="CategoryFileException">The text is not a category file.</exception>
    public CategoryEdit(string json, IReadOnlyList<ItemName> items)
    {
        _items = items;
        CategorySet.Read(json, items);
        try
        {
            _file = JsonNode.Parse(json, null, Lenient)!.AsObject();
            foreach (var (_, category) in Categories) _ = category!.AsObject().Count;
        }
        catch (ArgumentException e)   // a key that is there twice
        {
            throw new CategoryFileException(e.Message, e);
        }
    }

    private JsonObject Categories => _file["categories"]!.AsObject();

    /// <summary>Puts an item into one category, and takes it out of every other.</summary>
    /// <param name="item">The item.</param>
    /// <param name="from">A category the caller saw it in; null for none. The move is refused when that is no longer so.</param>
    /// <param name="to">Its new category; null for none.</param>
    public void Move(ItemName item, string? from, string? to)
    {
        if (to != null) Category(to);
        var before = Read();
        var holders = before.Names.Where(n => before.Contains(n, item.Id)).ToList();
        if (from == null ? holders.Count > 0 : !holders.Contains(from)) throw new EditException("changed");

        foreach (var holder in holders.Where(h => h != to)) TakeOut(holder, item);
        if (to != null && !holders.Contains(to)) PutIn(to, item);
    }

    /// <summary>Adds an empty category at the end.</summary>
    public void Add(string name) => Categories.Add(NewName(name, null), new JsonObject { ["words"] = new JsonArray(), ["items"] = new JsonArray() });

    /// <summary>Renames a category, which keeps its place.</summary>
    public void Rename(string from, string to)
    {
        var old = Category(from);
        var name = NewName(to, from);
        var at = Categories.IndexOf(from);
        Categories.RemoveAt(at);
        Categories.Insert(at, name, old);
    }

    /// <summary>Deletes a category; its items have none afterwards.</summary>
    public void Delete(string name)
    {
        Category(name);
        Categories.Remove(name);
    }

    /// <summary>Replaces the words that name chests of a category besides its own name.</summary>
    public void SetWords(string name, IReadOnlyList<string> words)
    {
        var category = Category(name);
        var kept = words.Select(w => w.Trim()).Where(w => w.Length > 0).DistinctBy(Words.Fold).ToList();
        if (!kept.TrueForAll(IsName)) throw new EditException("name_invalid");
        category["words"] = new JsonArray([.. kept.Select(w => (JsonNode)w)]);
    }

    /// <summary>The text of the changed file.</summary>
    public override string ToString() => _file.ToJsonString(Readable);

    private CategorySet Read() => CategorySet.Read(ToString(), _items);

    private JsonObject Category(string name) => Categories[name]?.AsObject() ?? throw new EditException("unknown_category");

    private string NewName(string raw, string? own)
    {
        var name = raw.Trim();
        if (name.Length == 0) throw new EditException("name_required");
        if (!IsName(name)) throw new EditException("name_invalid");
        if (Categories.Any(c => c.Key != own && Words.Fold(c.Key) == Words.Fold(name))) throw new EditException("name_taken");
        return name;
    }

    // A name without a letter or a digit can never match a chest.
    private static bool IsName(string name) => name.Length <= MaxName && !name.Any(char.IsControl) && Words.Split(name).Count > 0;

    private void TakeOut(string category, ItemName item)
    {
        Drop(category, entry => Names(entry, item));
        if (Read().Contains(category, item.Id)) Entries(category).Add((JsonNode)("-" + Entry(item)));   // a pattern holds it
    }

    private void PutIn(string category, ItemName item)
    {
        Drop(category, entry => entry.StartsWith('-') && Names(entry[1..].Trim(), item));
        if (!Read().Contains(category, item.Id)) Entries(category).Add((JsonNode)Entry(item));
    }

    private void Drop(string category, Predicate<string> which)
    {
        var entries = Entries(category);
        for (var i = entries.Count - 1; i >= 0; i--)
            if (which(entries[i]!.GetValue<string>().Trim())) entries.RemoveAt(i);
    }

    private JsonArray Entries(string category)
    {
        var owner = Category(category);
        if (owner["items"] is JsonArray entries) return entries;
        entries = [];
        owner["items"] = entries;
        return entries;
    }

    private static string Id(ItemName item) => item.Id.ToString(CultureInfo.InvariantCulture);
    private static string Entry(ItemName item) => item.Name.Length > 0 ? item.Name : Id(item);
    private static bool Names(string entry, ItemName item) => entry == Id(item) || entry.Equals(Entry(item), StringComparison.OrdinalIgnoreCase);
}
