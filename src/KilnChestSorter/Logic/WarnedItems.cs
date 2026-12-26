namespace KilnChestSorter.Logic;

/// <summary>The items each player was already told about, until they leave.</summary>
public sealed class WarnedItems
{
    private readonly Dictionary<ulong, HashSet<uint>> _players = [];

    /// <summary>The items this player was not told about yet. They count as told from now on.</summary>
    public IReadOnlyList<uint> Fresh(ulong player, IEnumerable<uint> items)
    {
        if (!_players.TryGetValue(player, out var told)) _players[player] = told = [];
        return [.. items.Where(told.Add)];
    }

    /// <summary>Forgets a player who left.</summary>
    public void Forget(ulong player) => _players.Remove(player);
}
