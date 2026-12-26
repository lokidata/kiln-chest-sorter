namespace KilnChestSorter.Logic;

/// <summary>A slot of a bag that is the same in every session, as the game's own ids are not.</summary>
/// <param name="Page">Which page of the bag, from 0.</param>
/// <param name="Index">Which slot of the page, 0 to 7.</param>
public readonly record struct BagPosition(int Page, int Index);

/// <summary>What <see cref="SlotLocks"/> needs of the game.</summary>
public interface ILockGame
{
    /// <summary>The pages of a player's bag, in an order that stays; empty while they are not known.</summary>
    IReadOnlyList<uint> BagPages(uint player);

    /// <summary>The locks saved for the player's character; null while that is not known.</summary>
    IReadOnlyList<BagPosition>? Load(uint player);

    /// <summary>Saves the locks of the player's character.</summary>
    void Save(uint player, IReadOnlyList<BagPosition> positions);

    /// <summary>Keeps what is in a slot there, until disposed; null when the game takes no more.</summary>
    IDisposable? Keep(ulong slot);

    /// <summary>Has the player's game mark these slots and no others; false when that could not be sent.</summary>
    bool Show(uint player, IReadOnlyList<ulong> slots);

    /// <summary>Tells a player that a lock was refused.</summary>
    void Refused(uint player);
}

/// <summary>The locked bag slots of the players in the world. A slot is a page and, from bit 32, an index. Tick thread only.</summary>
public sealed class SlotLocks(ILockGame game)
{
    private const int SlotsPerPage = 8;

    private readonly Dictionary<uint, Bag> _bags = [];

    /// <summary>Locks a slot of the player's bag, or unlocks it.</summary>
    public void Toggle(uint player, ulong slot)
    {
        Refresh(player);
        if (!_bags.TryGetValue(player, out var bag) || Position(game.BagPages(player), slot) is not { } position) return;
        if (bag.Rules.Remove(slot, out var rule))
        {
            rule.Dispose();
            bag.Positions.Remove(position);
        }
        else if (game.Keep(slot) is { } added)
        {
            bag.Rules.Add(slot, added);
            bag.Positions.Add(position);
        }
        else
        {
            game.Refused(player);
            return;
        }
        game.Save(player, [.. bag.Positions.OrderBy(p => p.Page).ThenBy(p => p.Index)]);
        Show(player, bag);
    }

    /// <summary>Follows the player's bag, whose pages change with the worn backpack: call it now and then.</summary>
    public void Refresh(uint player)
    {
        var pages = game.BagPages(player);
        if (pages.Count == 0) return;
        if (!_bags.TryGetValue(player, out var bag))
        {
            if (game.Load(player) is not { } saved) return;
            _bags[player] = bag = new Bag([.. saved]);
        }
        var slots = bag.Positions.Where(p => p.Page < pages.Count).Select(p => pages[p.Page] | (ulong)p.Index << 32).ToHashSet();
        foreach (var gone in bag.Rules.Keys.Where(s => !slots.Contains(s)).ToList())
        {
            bag.Rules.Remove(gone, out var rule);
            rule!.Dispose();
        }
        foreach (var slot in slots.Where(s => !bag.Rules.ContainsKey(s)))
        {
            if (game.Keep(slot) is not { } rule) break;
            bag.Rules.Add(slot, rule);
        }
        Show(player, bag);
    }

    /// <summary>True when the slot is locked and protected.</summary>
    public bool IsLocked(uint player, ulong slot) => _bags.TryGetValue(player, out var bag) && bag.Rules.ContainsKey(slot);

    /// <summary>Forgets a player, not what is saved.</summary>
    public void Left(uint player)
    {
        if (!_bags.Remove(player, out var bag)) return;
        foreach (var rule in bag.Rules.Values) rule.Dispose();
    }

    /// <summary>Forgets every player.</summary>
    public void Stop()
    {
        foreach (var player in _bags.Keys.ToList()) Left(player);
    }

    private static BagPosition? Position(IReadOnlyList<uint> pages, ulong slot)
    {
        var index = slot >> 32;
        for (var page = 0; page < pages.Count && index < SlotsPerPage; page++)
            if (pages[page] == (uint)slot) return new BagPosition(page, (int)index);
        return null;
    }

    private void Show(uint player, Bag bag)
    {
        if (bag.Shown?.SetEquals(bag.Rules.Keys) == true) return;
        bag.Shown = game.Show(player, [.. bag.Rules.Keys]) ? [.. bag.Rules.Keys] : null;
    }

    private sealed class Bag(HashSet<BagPosition> positions)
    {
        public HashSet<BagPosition> Positions { get; } = positions;
        public Dictionary<ulong, IDisposable> Rules { get; } = [];
        public HashSet<ulong>? Shown { get; set; }
    }
}
