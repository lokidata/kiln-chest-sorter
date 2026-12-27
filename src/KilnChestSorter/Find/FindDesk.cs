using KilnChestSorter.Logic;

namespace KilnChestSorter.Find;

/// <summary>On the server: the answers to the find windows of the players. Tick thread only.</summary>
/// <param name="categories">The categories now.</param>
/// <param name="chests">Looks for the chests of the players' bases.</param>
public sealed class FindDesk(Func<CategorySet> categories, Func<IReadOnlyList<uint>> chests)
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(5);

    private CategorySet? _set;
    private CategoriesMessage _message = new(0, false, []);
    private (TimeSpan At, ChestsMessage Found)? _looked;

    /// <summary>The categories; null when the player's game has them.</summary>
    /// <param name="known">The revision it has.</param>
    /// <param name="allowed">The player may see them.</param>
    public CategoriesMessage? Categories(uint known, bool allowed)
    {
        if (!allowed) return new CategoriesMessage(0, false, []);
        if (categories() is var now && now != _set)
        {
            // Never the revision of an earlier run of the server, which a player's game may still have.
            _message = CategoriesMessage.Of((uint)Random.Shared.NextInt64(1, uint.MaxValue), now);
            _set = now;
        }
        return known == _message.Revision ? null : _message;
    }

    /// <summary>The players' chests, a few seconds old at most.</summary>
    /// <param name="allowed">The player may see them.</param>
    /// <param name="now">A clock that only goes forward.</param>
    public ChestsMessage Chests(bool allowed, TimeSpan now)
    {
        if (!allowed) return new ChestsMessage([]);
        if (_looked is not { } last || now - last.At >= LookEvery) _looked = last = (now, new ChestsMessage(chests()));
        return last.Found;
    }
}
