using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class SlotLocksTests
{
    private const uint Ada = 1, Bob = 2;
    private const uint Small = 500, Big = 501, BobsPage = 600;

    private readonly FakeLockGame _game = new();
    private readonly SlotLocks _locks;

    public SlotLocksTests()
    {
        _locks = new SlotLocks(_game);
        _game.Pages[Ada] = [Small, Big];
        _game.Pages[Bob] = [BobsPage];
        _locks.Refresh(Ada);
        _locks.Refresh(Bob);
    }

    private static ulong Slot(uint page, int index) => page | (ulong)index << 32;

    [Fact]
    public void A_locked_slot_is_protected_shown_and_saved_by_its_place_in_the_bag()
    {
        _locks.Toggle(Ada, Slot(Big, 6));
        Assert.True(_locks.IsLocked(Ada, Slot(Big, 6)));
        Assert.Equal([Slot(Big, 6)], _game.Kept);
        Assert.Equal([Slot(Big, 6)], _game.Shown[Ada]);
        Assert.Equal([new BagPosition(1, 6)], _game.Saved[Ada]);
    }

    [Fact]
    public void The_key_again_unlocks()
    {
        _locks.Toggle(Ada, Slot(Big, 6));
        _locks.Toggle(Ada, Slot(Big, 6));
        Assert.False(_locks.IsLocked(Ada, Slot(Big, 6)));
        Assert.Empty(_game.Kept);
        Assert.Empty(_game.Shown[Ada]);
        Assert.Empty(_game.Saved[Ada]);
    }

    [Fact]
    public void A_lock_belongs_to_one_player()
    {
        _locks.Toggle(Ada, Slot(Small, 0));
        Assert.False(_locks.IsLocked(Bob, Slot(Small, 0)));
        Assert.Empty(_game.Shown[Bob]);
    }

    [Theory]
    [InlineData(BobsPage, 0)]   // someone else's bag
    [InlineData(999, 0)]        // a chest, the action bar
    [InlineData(Small, 8)]      // no such slot
    [InlineData(Small, 256)]    // more than the index
    public void Only_the_players_own_bag_can_be_locked(uint page, int index)
    {
        _locks.Toggle(Ada, Slot(page, index));
        Assert.Empty(_game.Kept);
        Assert.Empty(_game.Saved);
    }

    [Fact]
    public void Locks_are_back_in_the_next_session_with_its_own_slot_ids()
    {
        _locks.Toggle(Ada, Slot(Big, 6));
        _locks.Left(Ada);
        Assert.Empty(_game.Kept);
        _game.Pages[Ada] = [700, 701];
        _locks.Refresh(Ada);
        Assert.Equal([Slot(701, 6)], _game.Kept);
        Assert.Equal([Slot(701, 6)], _game.Shown[Ada]);
    }

    [Fact]
    public void Locks_of_a_bigger_backpack_wait_for_it()
    {
        _locks.Toggle(Ada, Slot(Small, 1));
        _locks.Toggle(Ada, Slot(Big, 6));
        _game.Pages[Ada] = [Small];
        _locks.Refresh(Ada);
        Assert.Equal([Slot(Small, 1)], _game.Kept);
        _locks.Toggle(Ada, Slot(Small, 2));
        Assert.Contains(new BagPosition(1, 6), _game.Saved[Ada]);
        _game.Pages[Ada] = [Small, 502];
        _locks.Refresh(Ada);
        Assert.Contains(Slot(502, 6), _game.Shown[Ada]);
    }

    [Fact]
    public void A_lock_without_protection_is_refused_and_not_shown()
    {
        _game.Free = 1;
        _locks.Toggle(Ada, Slot(Small, 0));
        _locks.Toggle(Ada, Slot(Small, 1));
        Assert.Equal([Slot(Small, 0)], _game.Shown[Ada]);
        Assert.Equal([new BagPosition(0, 0)], _game.Saved[Ada]);
        Assert.Equal([Ada], _game.Refusals);
        Assert.False(_locks.IsLocked(Ada, Slot(Small, 1)));
    }

    [Fact]
    public void A_saved_lock_that_finds_no_protection_gets_it_later()
    {
        _locks.Toggle(Ada, Slot(Small, 0));
        _locks.Left(Ada);
        _game.Free = 0;
        _locks.Refresh(Ada);
        Assert.Empty(_game.Shown[Ada]);
        Assert.Empty(_game.Refusals);
        _game.Free = 1;
        _locks.Refresh(Ada);
        Assert.Equal([Slot(Small, 0)], _game.Shown[Ada]);
    }

    [Fact]
    public void Nothing_is_locked_before_the_saved_locks_are_known()
    {
        const uint Cleo = 3;
        _game.Unknown.Add(Cleo);
        _game.Pages[Cleo] = [800];
        _locks.Refresh(Cleo);
        _locks.Toggle(Cleo, Slot(800, 0));
        Assert.Empty(_game.Saved);
        _game.Unknown.Clear();
        _locks.Refresh(Cleo);
        _locks.Toggle(Cleo, Slot(800, 0));
        Assert.Equal([new BagPosition(0, 0)], _game.Saved[Cleo]);
    }

    // The bag of a dead or leaving player can be unreadable for a moment.
    [Fact]
    public void A_bag_that_cannot_be_read_changes_nothing()
    {
        _locks.Toggle(Ada, Slot(Small, 0));
        _game.Pages[Ada] = [];
        _locks.Refresh(Ada);
        Assert.Equal([Slot(Small, 0)], _game.Kept);
    }

    [Fact]
    public void A_game_is_told_once_and_again_when_the_message_did_not_leave()
    {
        _game.Sends = 0;
        _game.CanShow = false;
        _locks.Toggle(Ada, Slot(Small, 0));
        _game.CanShow = true;
        _locks.Refresh(Ada);
        Assert.Equal([Slot(Small, 0)], _game.Shown[Ada]);
        var sends = _game.Sends;
        _locks.Refresh(Ada);
        Assert.Equal(sends, _game.Sends);
    }

    [Fact]
    public void The_end_of_a_world_ends_every_protection()
    {
        _locks.Toggle(Ada, Slot(Small, 0));
        _locks.Toggle(Bob, Slot(BobsPage, 3));
        _locks.Stop();
        Assert.Empty(_game.Kept);
        Assert.False(_locks.IsLocked(Ada, Slot(Small, 0)));
    }

    private sealed class FakeLockGame : ILockGame
    {
        public readonly Dictionary<uint, uint[]> Pages = [];
        public readonly Dictionary<uint, IReadOnlyList<BagPosition>> Saved = [];
        public readonly Dictionary<uint, ulong[]> Shown = [];
        public readonly List<ulong> Kept = [];
        public readonly List<uint> Refusals = [];
        public readonly HashSet<uint> Unknown = [];
        public int Free = 256;
        public bool CanShow = true;
        public int Sends;

        public IReadOnlyList<uint> BagPages(uint player) => Pages.GetValueOrDefault(player) ?? [];
        public IReadOnlyList<BagPosition>? Load(uint player) => Unknown.Contains(player) ? null : Saved.GetValueOrDefault(player) ?? [];
        public void Save(uint player, IReadOnlyList<BagPosition> positions) => Saved[player] = positions;
        public void Refused(uint player) => Refusals.Add(player);

        public IDisposable? Keep(ulong slot)
        {
            if (Free == 0) return null;
            Free--;
            Assert.DoesNotContain(slot, Kept);
            Kept.Add(slot);
            return new Rule(() =>
            {
                Free++;
                Kept.Remove(slot);
            });
        }

        public bool Show(uint player, IReadOnlyList<ulong> slots)
        {
            Sends++;
            if (CanShow) Shown[player] = [.. slots];
            return CanShow;
        }

        private sealed class Rule(Action end) : IDisposable
        {
            public void Dispose() => end();
        }
    }
}
