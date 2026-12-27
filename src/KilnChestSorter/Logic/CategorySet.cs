using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace KilnChestSorter.Logic;

/// <summary>An item of the game: its id, its debug name ("Material_T1_Wood_Logs") and the English name players see, empty without one.</summary>
public sealed record ItemName(uint Id, string Name, string Shown = "");

/// <summary>The category file cannot be read; the message says why.</summary>
public sealed class CategoryFileException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// The item categories chest names refer to, in the file format of ShroudLink's chestsort:
/// <c>{"categories": {"Ores": {"words": ["metals"], "items": ["*_Ore_*", "-*_Seedling", "123"]}}}</c>.
/// </summary>
public sealed class CategorySet
{
    private static readonly JsonDocumentOptions Lenient = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private readonly List<string> _names = [];
    private readonly List<string> _unknown = [];
    private readonly Dictionary<string, HashSet<uint>> _items = [];
    private readonly HashSet<uint> _categorised = [];
    private readonly Dictionary<string, IReadOnlyList<string>> _written = [];
    private readonly Dictionary<string, List<string>> _words = [];
    private readonly Dictionary<string, List<string>> _singulars = [];

    private int _longest;   // the most words in one name

    private CategorySet()
    {
    }

    /// <summary>The category names, in file order.</summary>
    public IReadOnlyList<string> Names => _names;

    /// <summary>The <c>items</c> entries that match no item, as "Category: entry".</summary>
    public IReadOnlyList<string> UnknownEntries => _unknown;

    /// <summary>Reads a category file.</summary>
    /// <param name="json">The text of the file.</param>
    /// <param name="items">Every item of the game, to resolve debug names and wildcards.</param>
    /// <exception cref="CategoryFileException">The text is not a category file.</exception>
    public static CategorySet Read(string json, IReadOnlyList<ItemName> items)
    {
        try
        {
            using var file = JsonDocument.Parse(json, Lenient);
            if (file.RootElement.ValueKind != JsonValueKind.Object ||
                !file.RootElement.TryGetProperty("categories", out var categories) ||
                categories.ValueKind != JsonValueKind.Object)
                throw new CategoryFileException("there is no \"categories\" object");

            var set = new CategorySet();
            var catalogue = items.ToLookup(i => i.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var category in categories.EnumerateObject()) set.Add(category.Name, category.Value, catalogue);
            return set;
        }
        catch (JsonException e)
        {
            throw new CategoryFileException(e.Message, e);
        }
    }

    /// <summary>A set made of its parts, as another set had them.</summary>
    /// <param name="categories">The name, the other words for chests, and the items of each category.</param>
    public static CategorySet Of(IEnumerable<(string Name, IReadOnlyList<string> Words, IReadOnlyList<uint> Items)> categories)
    {
        var set = new CategorySet();
        foreach (var (name, words, items) in categories) set.Add(name, words, [.. items]);
        return set;
    }

    /// <summary>The items of a category.</summary>
    public IReadOnlyCollection<uint> ItemsOf(string category) => _items[category];

    /// <summary>The words that name chests of a category besides its own name, as the file has them.</summary>
    public IReadOnlyList<string> WordsOf(string category) => _written[category];

    /// <summary>True when the category holds the item.</summary>
    public bool Contains(string category, uint item) => _items.TryGetValue(category, out var items) && items.Contains(item);

    /// <summary>True when any category holds the item.</summary>
    public bool IsCategorised(uint item) => _categorised.Contains(item);

    /// <summary>
    /// The categories a chest name mentions, in the order of its words. A name of several words counts as a whole, and wins
    /// over the names in it: "Precious stones" is not also "Stones".
    /// </summary>
    public IReadOnlyList<string> MatchChest(string? chestName) => Match(chestName).Categories;

    /// <summary>The words of a chest name that mention no category, as they are written.</summary>
    public IReadOnlyList<string> Ignored(string? chestName) => Match(chestName).Ignored;

    private (IReadOnlyList<string> Categories, IReadOnlyList<string> Ignored) Match(string? chestName)
    {
        var (found, ignored) = (new List<string>(), new List<string>());
        var written = Words.Written(chestName);
        List<string> words = [.. written.Select(Words.Fold)];
        for (var at = 0; at < words.Count;)
        {
            var length = Math.Min(_longest, words.Count - at);
            List<string>? categories = null;
            while (length > 0 && !Find([.. words.Skip(at).Take(length)], out categories)) length--;
            foreach (var category in categories ?? [])
                if (!found.Contains(category)) found.Add(category);
            if (length == 0) ignored.Add(written[at]);
            at += Math.Max(length, 1);
        }
        return (found, ignored);
    }

    private bool Find(IReadOnlyList<string> words, [NotNullWhen(true)] out List<string>? categories) =>
        _words.TryGetValue(Phrase(words), out categories) || _singulars.TryGetValue(Phrase(words.Select(Words.Singular)), out categories);

    private static string Phrase(IEnumerable<string> words) => string.Join(' ', words);

    private void Add(string name, JsonElement category, ILookup<string, ItemName> items)
    {
        if (category.ValueKind != JsonValueKind.Object)
            throw new CategoryFileException($"category \"{name}\" is not an object");

        var ids = new HashSet<uint>();
        foreach (var entry in Strings(name, category, "items")) AddItems(name, entry, ids, items);
        Add(name, [.. Strings(name, category, "words")], ids);
    }

    private void Add(string name, IReadOnlyList<string> words, HashSet<uint> items)
    {
        _names.Add(name);
        _items[name] = items;
        _categorised.UnionWith(items);
        _written[name] = words;
        foreach (var word in words.Prepend(name)) AddWord(name, word);
    }

    private void AddItems(string category, string entry, HashSet<uint> ids, ILookup<string, ItemName> items)
    {
        var remove = entry.StartsWith('-');
        var pattern = remove ? entry[1..].Trim() : entry;
        var matches = Resolve(pattern, items);
        if (matches.Count == 0) _unknown.Add($"{category}: {entry}");
        if (remove) ids.ExceptWith(matches);
        else ids.UnionWith(matches);
    }

    private void AddWord(string category, string word)
    {
        var words = Words.Split(word);
        if (words.Count == 0) return;
        _longest = Math.Max(_longest, words.Count);
        Link(_words, Phrase(words), category);
        Link(_singulars, Phrase(words.Select(Words.Singular)), category);
    }

    private static void Link(Dictionary<string, List<string>> words, string word, string category)
    {
        if (!words.TryGetValue(word, out var categories)) words[word] = categories = [];
        if (!categories.Contains(category)) categories.Add(category);
    }

    private static IEnumerable<string> Strings(string category, JsonElement owner, string key)
    {
        if (!owner.TryGetProperty(key, out var list)) yield break;
        if (list.ValueKind != JsonValueKind.Array)
            throw new CategoryFileException($"\"{key}\" of category \"{category}\" is not a list");
        foreach (var entry in list.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String)
                throw new CategoryFileException($"\"{key}\" of category \"{category}\" holds {entry.GetRawText()}, which is not a text");
            if (entry.GetString()!.Trim() is { Length: > 0 } text) yield return text;
        }
    }

    private static List<uint> Resolve(string pattern, ILookup<string, ItemName> items)
    {
        if (uint.TryParse(pattern, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return [id];
        if (!pattern.Contains('*')) return [.. items[pattern].Select(i => i.Id)];
        var parts = pattern.Split('*');
        return [.. items.Where(name => Matches(parts, name.Key)).SelectMany(name => name).Select(i => i.Id)];
    }

    // The texts between the '*' of a pattern must follow each other in the name; the first starts it, the last ends it.
    private static bool Matches(string[] parts, string name)
    {
        const StringComparison ignoreCase = StringComparison.OrdinalIgnoreCase;
        var (first, last) = (parts[0], parts[^1]);
        if (name.Length < first.Length + last.Length || !name.StartsWith(first, ignoreCase) || !name.EndsWith(last, ignoreCase))
            return false;
        var at = first.Length;
        var end = name.Length - last.Length;
        foreach (var part in parts[1..^1])
        {
            var found = name.IndexOf(part, at, end - at, ignoreCase);
            if (found < 0) return false;
            at = found + part.Length;
        }
        return true;
    }
}
