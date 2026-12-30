using Kiln;
using Kiln.TestKit;
using KilnChestSorter.Locks;

namespace KilnChestSorter.Tests;

/// <summary>Locked slots in the player's game: the gold frames, and the slot the key takes.</summary>
public sealed class LockMarkTests : IDisposable
{
    private const ulong LockedId = 77 | 2ul << 32;
    private static readonly EntityId Chest = new(500);
    private static readonly FakeInventorySlot Locked = new(7, 3, InventoryPage: 77, SlotIndex: 2), Free = Locked with { SlotIndex = 3 };

    private readonly KilnHarness _kiln = new(new KilnHarnessOptions { Side = HarnessSide.JoinedClient });
    private readonly LockLink _link;
    private long _now = 10_000;
    private HudScreen _hud = HudScreen.Backpack;

    public LockMarkTests()
    {
        _kiln.Load<ChestSorterMod>();
        _kiln.Step(5);
        _link = _kiln.Run(() => new LockLink("test", null!, (_, _) => { }, () => _kiln.UiInventory.Screen, () => _now, () => _hud));
        _kiln.Run(() => _link.Show([LockedId]));
    }

    public void Dispose()
    {
        _link.Dispose();
        _kiln.Dispose();
    }

    // Seen in the game (0.2.0-dev.33.38): its window to rename a chest is no screen of its own, the bag is drawn behind it,
    // and the only thing that changes is that no slot is selected any more. The mouse still finds the slots.
    private void OpenChest(bool isRenamed)
    {
        _kiln.UiInventory.OpenChest(Chest, Locked, Free);
        _kiln.UiInventory.Select(isRenamed ? null : 1);
        _kiln.UiInventory.Hover(0);
    }

    [Fact]
    public void An_open_chest_shows_the_marks_and_the_key_takes_the_slot_under_the_mouse()
    {
        OpenChest(isRenamed: false);
        Assert.NotNull(_kiln.UiInventory.MarkOf(0));
        Assert.Null(_kiln.UiInventory.MarkOf(1));
        Assert.Equal(LockedId, _kiln.Run(_link.SlotToLock));
    }

    [Fact]
    public void The_window_to_rename_a_chest_has_no_marks_over_it_and_the_key_is_a_letter()
    {
        OpenChest(isRenamed: true);
        Assert.Null(_kiln.UiInventory.MarkOf(0));
        Assert.Null(_kiln.Run(_link.SlotToLock));
        OpenChest(isRenamed: false);
        Assert.NotNull(_kiln.UiInventory.MarkOf(0));
    }

    // The game selects none for a frame when the mouse takes over from the keys.
    [Fact]
    public void Marks_do_not_blink()
    {
        OpenChest(isRenamed: false);
        Assert.NotNull(_kiln.UiInventory.MarkOf(0));
        OpenChest(isRenamed: true);
        _now += 50;
        Assert.NotNull(_kiln.UiInventory.MarkOf(0));
        _now += 100;
        Assert.Null(_kiln.UiInventory.MarkOf(0));
    }

    [Fact]
    public void The_bag_and_the_action_bar_need_no_selected_slot()
    {
        _kiln.UiInventory.OpenBackpack(Locked);
        _kiln.UiInventory.Hover(0);
        Assert.NotNull(_kiln.UiInventory.MarkOf(0));
        Assert.Equal(LockedId, _kiln.Run(_link.SlotToLock));
        _hud = HudScreen.InGame;
        _kiln.UiInventory.Draw(_hud, Locked);
        Assert.NotNull(_kiln.UiInventory.MarkOf(0));
        Assert.Null(_kiln.Run(_link.SlotToLock));
    }

    // Seen in the game (0.2.0-dev.33.44): a station's window to choose what it makes is no screen of its own, the bag is drawn
    // behind it, and a slot stays selected, so nothing sure tells that it is open. The key does nothing at a station.
    [Theory]
    [InlineData(HudScreen.FactoryCrafting)]
    [InlineData(HudScreen.StationBasedCrafting)]
    [InlineData(HudScreen.NpcCrafting)]
    public void A_station_has_no_marks(HudScreen station)
    {
        _hud = station;
        _kiln.UiInventory.Draw(station, Locked, Free);
        _kiln.UiInventory.Select(1);
        _kiln.UiInventory.Hover(0);
        Assert.Null(_kiln.UiInventory.MarkOf(0));
        Assert.Null(_kiln.Run(_link.SlotToLock));
    }
}
