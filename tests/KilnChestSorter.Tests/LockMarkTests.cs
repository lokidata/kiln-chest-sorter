using Kiln;
using Kiln.TestKit;
using KilnChestSorter.Locks;

namespace KilnChestSorter.Tests;

/// <summary>The gold frames of locked slots in the player's game.</summary>
public sealed class LockMarkTests
{
    private static readonly EntityId Chest = new(500);
    private static readonly FakeInventorySlot Locked = new(7, 3, InventoryPage: 77, SlotIndex: 2), Free = Locked with { SlotIndex = 3 };

    // The game still draws the bag behind its window to rename a chest, and Kiln draws marks over all of it.
    [Fact]
    public void Marks_are_only_on_the_screens_where_a_slot_can_be_locked()
    {
        using var kiln = new KilnHarness(new KilnHarnessOptions { Side = HarnessSide.JoinedClient });
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        using var link = kiln.Run(() => new LockLink("test", null!, (_, _) => { }, () => kiln.UiInventory.Screen));
        kiln.Run(() => link.Show([77 | 2ul << 32]));
        kiln.UiInventory.OpenBackpack(Locked, Free);
        Assert.NotNull(kiln.UiInventory.MarkOf(0));
        Assert.Null(kiln.UiInventory.MarkOf(1));
        kiln.UiInventory.OpenChest(Chest, Locked);
        Assert.NotNull(kiln.UiInventory.MarkOf(0));
        kiln.UiInventory.Draw(HudScreen.Rename, Locked);
        Assert.Null(kiln.UiInventory.MarkOf(0));
        kiln.UiInventory.OpenChest(Chest, Locked);
        Assert.NotNull(kiln.UiInventory.MarkOf(0));
    }
}
