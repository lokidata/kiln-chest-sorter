namespace KilnChestSorter.Logic;

/// <summary>A chest near the player, as their own game knows it.</summary>
/// <param name="Id">Its entity.</param>
/// <param name="Name">The name a player gave it, or null.</param>
/// <param name="Distance">Metres from the player.</param>
/// <param name="Items">The kinds of items in it.</param>
public sealed record NearbyChest(uint Id, string? Name, double Distance, IReadOnlySet<uint> Items);

/// <summary>What makes a chest stand out in the player's game.</summary>
public interface IChestSigns
{
    /// <summary>Makes a chest stand out until the result is disposed; null when it cannot.</summary>
    /// <param name="chest">The chest.</param>
    /// <param name="time">How long it will be.</param>
    IDisposable? Light(NearbyChest chest, TimeSpan time);
}

/// <summary>The chests that stand out now: those of the last search, for a time. One thread only.</summary>
public sealed class ChestLights(IChestSigns signs)
{
    /// <summary>The most chests at once: more would hide each other.</summary>
    public const int Most = 64;

    private readonly List<IDisposable> _lit = [];
    private TimeSpan _until;

    /// <summary>The chests within a distance, nearest first.</summary>
    public static IReadOnlyList<NearbyChest> Near(IEnumerable<NearbyChest> chests, double metres) =>
        [.. chests.Where(c => c.Distance <= metres).OrderBy(c => c.Distance)];

    /// <summary>Shows these chests and no others.</summary>
    /// <returns>How many are shown.</returns>
    public int Show(IReadOnlyList<NearbyChest> chests, TimeSpan time, TimeSpan now)
    {
        Stop();
        _lit.AddRange(chests.Take(Most).Select(c => signs.Light(c, time)).OfType<IDisposable>());
        _until = now + time;
        return _lit.Count;
    }

    /// <summary>Ends what is over.</summary>
    public void Step(TimeSpan now)
    {
        if (_lit.Count > 0 && now >= _until) Stop();
    }

    /// <summary>Ends everything.</summary>
    public void Stop()
    {
        foreach (var light in _lit) light.Dispose();
        _lit.Clear();
    }
}
