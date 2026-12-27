using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class ChestLightsTests
{
    private readonly FakeSigns _signs = new();
    private readonly ChestLights _lights;

    public ChestLightsTests() => _lights = new ChestLights(_signs);

    [Fact]
    public void Chests_are_shown_nearest_first_and_only_within_reach()
    {
        var near = ChestLights.Near([Chest(1, 30), Chest(2, 5), Chest(3, 51), Chest(4, 50)], 50);
        Assert.Equal([2u, 1u, 4u], near.Select(c => c.Id));
    }

    [Fact]
    public void A_shown_chest_goes_out_when_its_time_is_over()
    {
        _lights.Show([Chest(1), Chest(2)], TimeSpan.FromSeconds(15), At(100));
        _lights.Step(At(114.9));
        Assert.Equal([1u, 2u], _signs.Lit);
        _lights.Step(At(115));
        Assert.Empty(_signs.Lit);
    }

    [Fact]
    public void A_new_search_replaces_the_last_one_and_starts_the_time_again()
    {
        _lights.Show([Chest(1), Chest(2)], TimeSpan.FromSeconds(15), At(0));
        _lights.Show([Chest(2), Chest(3)], TimeSpan.FromSeconds(15), At(10));
        _lights.Step(At(20));
        Assert.Equal([2u, 3u], _signs.Lit);
    }

    [Fact]
    public void One_chest_that_cannot_be_shown_does_not_stop_the_others()
    {
        _signs.Broken = 1;
        Assert.Equal(1, _lights.Show([Chest(1), Chest(2)], TimeSpan.FromSeconds(15), At(0)));
        Assert.Equal([2u], _signs.Lit);
    }

    [Fact]
    public void Only_so_many_chests_are_shown_at_once()
    {
        var shown = _lights.Show([.. Enumerable.Range(1, 200).Select(i => Chest((uint)i, i))], TimeSpan.FromSeconds(15), At(0));
        Assert.Equal(ChestLights.Most, shown);
        Assert.Equal(ChestLights.Most, _signs.Lit.Count);
    }

    [Fact]
    public void Everything_goes_out_at_a_stop()
    {
        _lights.Show([Chest(1)], TimeSpan.FromSeconds(15), At(0));
        _lights.Stop();
        Assert.Empty(_signs.Lit);
    }

    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);
    private static NearbyChest Chest(uint id, double distance = 1) => new(id, null, distance, new HashSet<uint>());

    private sealed class FakeSigns : IChestSigns
    {
        private readonly List<uint> _lit = [];
        public uint Broken { get; set; }
        public IReadOnlyList<uint> Lit => _lit;

        public IDisposable? Light(NearbyChest chest, TimeSpan time)
        {
            if (chest.Id == Broken) return null;
            _lit.Add(chest.Id);
            return new Sign(() => _lit.Remove(chest.Id));
        }

        private sealed class Sign(Action end) : IDisposable
        {
            public void Dispose() => end();
        }
    }
}
