using Kiln;

namespace KilnChestSorter.Locks;

/// <summary>From a player's game to the server: the key was pressed over a slot.</summary>
/// <param name="Slot">The slot, as in <see cref="SlotId"/>.</param>
public sealed record ToggleLock(ulong Slot) : INetMessage<ToggleLock>
{
    /// <inheritdoc/>
    public void Encode(NetWriter w) => w.UInt64(Slot);

    /// <inheritdoc/>
    public static ToggleLock Decode(ref NetReader r) => new(r.UInt64());
}

/// <summary>From the server to a player's game: every slot to mark.</summary>
/// <param name="Slots">The slots, as in <see cref="SlotId"/>.</param>
public sealed record LockedSlots(IReadOnlyList<ulong> Slots) : INetMessage<LockedSlots>
{
    /// <inheritdoc/>
    public void Encode(NetWriter w)
    {
        w.UInt16((ushort)Slots.Count);
        foreach (var slot in Slots) w.UInt64(slot);
    }

    /// <inheritdoc/>
    public static LockedSlots Decode(ref NetReader r)
    {
        var slots = new ulong[r.UInt16()];
        for (var i = 0; i < slots.Length; i++) slots[i] = r.UInt64();
        return new(slots);
    }
}
