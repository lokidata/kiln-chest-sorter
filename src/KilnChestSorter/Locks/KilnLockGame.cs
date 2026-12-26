#pragma warning disable KILN121   // ChestSorterMod.Start asks for these capabilities once, before anything runs
using Kiln;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Locks;

/// <summary>The bags of players through Kiln's services. Tick thread only.</summary>
/// <param name="log">The mod's log.</param>
/// <param name="show">Has a player's game mark slots; false when it could not be told.</param>
/// <param name="refused">Tells a player that a lock was refused.</param>
internal sealed class KilnLockGame(Logger log, Func<EntityId, IReadOnlyList<ulong>, bool> show, Action<uint> refused) : ILockGame
{
    private const string Key = "locks";

    private bool _full;

    public IReadOnlyList<uint> BagPages(uint player)
    {
        var entity = new EntityId(player);
        if (Items.Read(entity) is not { } inventory || KilnGame.ActionBars(entity) is not { } bars) return [];
        return [.. inventory.Slots.Where(s => s.Category == InventoryCategory.Generic).Select(s => s.Slot.Inventory.Value).Distinct().Where(p => !bars.Contains(p))];
    }

    public IReadOnlyList<BagPosition>? Load(uint player)
    {
        var character = CharacterData.KeyOf(new EntityId(player));
        if (character.IsNone) return null;
        return CharacterData.TryGet<SavedLocks>(character, Key, out var saved) ? saved!.Slots : [];
    }

    public void Save(uint player, IReadOnlyList<BagPosition> positions)
    {
        var character = CharacterData.KeyOf(new EntityId(player));
        if (!character.IsNone) CharacterData.Set(character, Key, new SavedLocks { Slots = [.. positions] });
    }

    public IDisposable? Keep(ulong slot)
    {
        try
        {
            var rule = Items.Transfers.Keep(new SlotId(slot));
            _full = false;
            return rule;
        }
        catch (KilnUnavailableException e)
        {
            if (!_full) log.Warn($"a locked slot cannot be protected: {e.Message}");   // 256 rules are active, for example
            _full = true;
            return null;
        }
    }

    public bool Show(uint player, IReadOnlyList<ulong> slots) => show(new EntityId(player), slots);

    public void Refused(uint player) => refused(player);

    /// <summary>What is saved for a character of a world.</summary>
    internal sealed class SavedLocks
    {
        /// <summary>The locked slots.</summary>
        public List<BagPosition> Slots { get; set; } = [];
    }
}
