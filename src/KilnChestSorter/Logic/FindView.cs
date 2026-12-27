namespace KilnChestSorter.Logic;

/// <summary>An item in the find window.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Label">Its name in the player's language.</param>
/// <param name="Categories">The categories that hold it, none for an item without one.</param>
public sealed record FoundItem(uint Id, string Label, IReadOnlyList<string> Categories);

/// <summary>What the find window lists. It is asked every frame, so an answer stays until something changes.
/// One thread only.</summary>
public sealed class FindView
{
    private readonly Dictionary<string, IReadOnlyList<FoundItem>> _of = [];
    private IReadOnlyList<ItemName> _items = [];
    private Func<uint, string?> _nameOf = _ => null;
    private CategorySet? _set;
    private (string Query, IReadOnlyList<FoundItem> Found)? _last;

    /// <summary>The names of the categories, by the alphabet.</summary>
    public IReadOnlyList<string> CategoryNames { get; private set; } = [];

    /// <summary>Takes the items the game names.</summary>
    /// <param name="items">The items.</param>
    /// <param name="nameOf">Their names in the player's language.</param>
    public void Items(IReadOnlyList<ItemName> items, Func<uint, string?> nameOf)
    {
        (_items, _nameOf) = (items, nameOf);
        Forget();
    }

    /// <summary>Takes the server's categories; null while they are not known.</summary>
    public void Categories(CategorySet? set)
    {
        _set = set;
        CategoryNames = [.. (set?.Names ?? []).OrderBy(Words.Fold, StringComparer.Ordinal)];
        Forget();
    }

    /// <summary>The items a player looks for; all of them, by name, before a word is typed.</summary>
    public IReadOnlyList<FoundItem> Find(string query)
    {
        query = query.Trim();
        if (_last is { } last && last.Query == query) return last.Found;
        IReadOnlyList<FoundItem> found = query.Length == 0 ? ByName(_items) : [.. ItemSearch.Find(_items, _nameOf, query).Select(f => Found(f.Item.Id, f.Label))];
        _last = (query, found);
        return found;
    }

    /// <summary>The items of a category, by name.</summary>
    public IReadOnlyList<FoundItem> In(string category)
    {
        if (!_of.TryGetValue(category, out var items)) _of[category] = items = ByName(_items.Where(i => _set?.Contains(category, i.Id) == true));
        return items;
    }

    private IReadOnlyList<FoundItem> ByName(IEnumerable<ItemName> items) =>
        [.. items.Select(i => Found(i.Id, _nameOf(i.Id) ?? i.Shown)).OrderBy(i => Words.Fold(i.Label), StringComparer.Ordinal)];

    private FoundItem Found(uint item, string label) => new(item, label, [.. CategoryNames.Where(c => _set!.Contains(c, item))]);

    private void Forget()
    {
        _last = null;
        _of.Clear();
    }
}
