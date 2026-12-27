using Kiln;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Find;

/// <summary>From a player's game: what are the categories? The server only answers with others than the known ones.</summary>
/// <param name="Known">The revision the game has; 0 for none.</param>
public sealed record AskCategories(uint Known) : INetMessage<AskCategories>
{
    /// <inheritdoc/>
    public void Encode(NetWriter w) => w.UInt32(Known);

    /// <inheritdoc/>
    public static AskCategories Decode(ref NetReader r) => new(r.UInt32());
}

/// <summary>From the server: the categories.</summary>
/// <param name="Revision">Goes with these categories.</param>
/// <param name="Allowed">False when the player may not see them; there are none then.</param>
/// <param name="Categories">Name, other words for chests, and items of each.</param>
public sealed record CategoriesMessage(uint Revision, bool Allowed, IReadOnlyList<(string Name, IReadOnlyList<string> Words, IReadOnlyList<uint> Items)> Categories)
    : INetMessage<CategoriesMessage>
{
    /// <summary>The message with every category of a set.</summary>
    public static CategoriesMessage Of(uint revision, CategorySet set) =>
        new(revision, true, [.. set.Names.Select(n => (n, set.WordsOf(n), (IReadOnlyList<uint>)[.. set.ItemsOf(n)]))]);

    /// <summary>The set the message was made of.</summary>
    public CategorySet ToSet() => CategorySet.Of(Categories);

    /// <inheritdoc/>
    public void Encode(NetWriter w)
    {
        w.UInt32(Revision).Bool(Allowed).VarUInt((uint)Categories.Count);
        foreach (var (name, words, items) in Categories)
        {
            w.String(name).VarUInt((uint)words.Count);
            foreach (var word in words) w.String(word);
            FindNumbers.Write(w, items);
        }
    }

    /// <inheritdoc/>
    public static CategoriesMessage Decode(ref NetReader r)
    {
        var (revision, allowed) = (r.UInt32(), r.Bool());
        var categories = new List<(string, IReadOnlyList<string>, IReadOnlyList<uint>)>();
        for (var left = r.VarUInt(); left > 0; left--)
        {
            var name = r.String();
            var words = new List<string>();
            for (var more = r.VarUInt(); more > 0; more--) words.Add(r.String());
            categories.Add((name, words, FindNumbers.Read(ref r)));
        }
        return new(revision, allowed, categories);
    }
}

/// <summary>From a player's game: which containers are the players' chests?</summary>
public sealed record AskChests : INetMessage<AskChests>
{
    /// <inheritdoc/>
    public void Encode(NetWriter w)
    {
    }

    /// <inheritdoc/>
    public static AskChests Decode(ref NetReader r) => new();
}

/// <summary>From the server: the chests of the players' bases.</summary>
/// <param name="Chests">Their entities.</param>
public sealed record ChestsMessage(IReadOnlyList<uint> Chests) : INetMessage<ChestsMessage>
{
    /// <inheritdoc/>
    public void Encode(NetWriter w) => FindNumbers.Write(w, Chests);

    /// <inheritdoc/>
    public static ChestsMessage Decode(ref NetReader r) => new(FindNumbers.Read(ref r));
}

internal static class FindNumbers
{
    public static void Write(NetWriter w, IReadOnlyList<uint> numbers)
    {
        w.VarUInt((uint)numbers.Count);
        foreach (var number in numbers) w.UInt32(number);
    }

    // Read one by one: a wrong count ends at the end of the message, not in a huge array.
    public static List<uint> Read(ref NetReader r)
    {
        var numbers = new List<uint>();
        for (var left = r.VarUInt(); left > 0; left--) numbers.Add(r.UInt32());
        return numbers;
    }
}
