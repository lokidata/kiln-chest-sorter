using Kiln;
using Kiln.TestKit;
using KilnChestSorter.Locks;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class KilnLockGameTests : IDisposable
{
    private readonly KilnHarness _kiln = new();
    private readonly FakePlayer _ada;
    private readonly KilnLockGame _game = new(null!, (_, _) => true, _ => { });

    public KilnLockGameTests()
    {
        _ada = _kiln.Players.Join("Ada");
        _kiln.Step(2);
    }

    public void Dispose() => _kiln.Dispose();

    [Fact]
    public void The_pages_of_an_empty_bag_are_known_without_the_action_bar() => _kiln.Run(() =>
    {
        var pages = Items.Read(_ada.Entity)!.Slots.Select(s => s.Slot.Inventory.Value).Distinct().ToList();
        ActionBars(pages[1], pages[3]);
        Assert.Equal([pages[0], pages[2], pages[4]], _game.BagPages(_ada.Entity.Value));
    });

    // With the bars among them, the pages would be counted wrong and other slots locked.
    [Fact]
    public void The_pages_are_not_known_while_the_action_bar_is_not() =>
        _kiln.Run(() => Assert.Empty(_game.BagPages(_ada.Entity.Value)));

    [Fact]
    public void An_unknown_player_has_no_pages_and_no_locks() => _kiln.Run(() =>
    {
        Assert.Empty(_game.BagPages(999_999));
        Assert.Null(_game.Load(999_999));
    });

    [Fact]
    public void The_locks_are_saved_with_the_character()
    {
        _kiln.Load<SavingMod>(new ModManifest("saving-test"));
        _kiln.Step(2);
        Assert.True(_kiln.HasLog("locks before: none, after: 0:3 2:7"), _kiln.DumpLogs());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(70)]
    public void The_messages_arrive_as_they_were_sent(int count)
    {
        var slots = Enumerable.Range(1, count).Select(i => (uint)i | 7UL << 32).ToArray();
        var writer = new NetWriter();
        new LockedSlots(slots).Encode(writer);
        var reader = new NetReader(writer.ToArray());
        Assert.Equal(slots, LockedSlots.Decode(ref reader).Slots);

        writer = new NetWriter();
        new ToggleLock(5 | 7UL << 32).Encode(writer);
        reader = new NetReader(writer.ToArray());
        Assert.Equal(new ToggleLock(5 | 7UL << 32), ToggleLock.Decode(ref reader));
    }

    private void ActionBars(uint first, uint second)
    {
        var selection = new byte[GameTypes.Find("SlotSelection")!.Size];
        BitConverter.GetBytes(first).CopyTo(selection, 0xa0);
        BitConverter.GetBytes(second).CopyTo(selection, 0xa4);
        _kiln.Entities.SetBytes(_ada.Entity, "SlotSelection", selection);
    }

    /// <summary>Kiln saves data for the mod whose code runs, so a mod has to do it.</summary>
    public sealed class SavingMod : Mod
    {
        public override void OnLoad()
        {
            var player = Players.All.Single().Entity.Value;
            var game = new KilnLockGame(Log, (_, _) => true, _ => { });
            var before = game.Load(player)!;
            game.Save(player, [new BagPosition(0, 3), new BagPosition(2, 7)]);
            Log.Info($"locks before: {(before.Count == 0 ? "none" : "some")}, after: {string.Join(' ', game.Load(player)!.Select(p => $"{p.Page}:{p.Index}"))}");
        }
    }
}
