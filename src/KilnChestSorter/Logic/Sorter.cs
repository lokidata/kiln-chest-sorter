namespace KilnChestSorter.Logic;

/// <summary>
/// Sorts a player's bag into named chests after the game's quick stacks. A Quick Stack Station puts things away about a
/// third of a second after it is used, so the items with a category are protected at the interaction: the named chests get
/// them first, and the game's own quick stack takes what is left. Tick thread only.
/// </summary>
/// <param name="game">The game.</param>
/// <param name="categories">The categories now.</param>
/// <param name="language">The language of the messages.</param>
/// <param name="locked">True for a bag slot its player locked.</param>
/// <param name="tellFull">False when players do not want to hear of full chests.</param>
public sealed class Sorter(IGame game, Func<CategorySet> categories, Func<MessageLanguage> language, Func<uint, ulong, bool>? locked = null, Func<bool>? tellFull = null)
{
    /// <summary>How long a protection waits for the station; in real time, as the length of a server step varies.</summary>
    private static readonly TimeSpan ProtectionTime = TimeSpan.FromSeconds(3);

    private readonly Dictionary<uint, Protection> _protections = [];
    private readonly Dictionary<uint, Batch> _batches = [];
    private readonly HashSet<uint> _busy = [];
    private readonly WarnedItems _warned = new();
    private TimeSpan _now;

    /// <summary>True for the template name of a Quick Stack Station (the game gives them no interaction kind of their own).</summary>
    public static bool IsQuickStackStation(string? template) =>
        template?.StartsWith("Prop_Storage_Loot_Drop_Station_", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>A player used a Quick Stack Station, which has not put anything away yet.</summary>
    public void StationUsed(uint player)
    {
        EndProtection(player);
        var rules = SortPlanner.ToProtect(Bag(player), categories()).Select(item => game.Protect(player, item)).OfType<IDisposable>();
        _protections[player] = new Protection([.. rules], _now + ProtectionTime);
    }

    /// <summary>The game's quick stack ran from a player into a chest: the R key, or a station for each chest in its reach.</summary>
    /// <param name="player">The player.</param>
    /// <param name="chest">The chest.</param>
    /// <param name="moved">How many items the game moved; 0 when the chest took nothing.</param>
    public void Transferred(uint player, uint chest, int moved)
    {
        if (!_batches.TryGetValue(player, out var batch)) _batches[player] = batch = new Batch();
        if (!batch.Chests.Contains(chest)) batch.Chests.Add(chest);
        batch.Stacked += moved;
    }

    /// <summary>Once per server step, after its transfers were reported.</summary>
    /// <param name="now">A clock that only goes forward.</param>
    public void Step(TimeSpan now)
    {
        _now = now;
        foreach (var (player, batch) in _batches.ToList())
        {
            if (!_busy.Add(player)) continue;
            _batches.Remove(player);
            _protections.Remove(player, out var protection);
            _ = Sort(player, batch, protection);
        }
        foreach (var (player, protection) in _protections.ToList())
            if (now >= protection.Until) EndProtection(player);
    }

    /// <summary>Forgets a player.</summary>
    public void PlayerLeft(uint player)
    {
        EndProtection(player);
        _batches.Remove(player);
        _warned.Forget(player);
    }

    /// <summary>Ends every protection.</summary>
    public void Stop()
    {
        foreach (var player in _protections.Keys.ToList()) EndProtection(player);
        _batches.Clear();
    }

    // What the player locked is not the sorter's business.
    private IReadOnlyList<BagStack> Bag(uint player) => [.. game.Bag(player).Where(s => locked?.Invoke(player, s.Slot) != true)];

    private void EndProtection(uint player)
    {
        if (_protections.Remove(player, out var protection)) protection.End();
    }

    private async Task Sort(uint player, Batch batch, Protection? protection)
    {
        try
        {
            var set = categories();
            var chests = batch.Chests.Select(c => new ChestInfo(c, game.ChestName(c))).ToList();
            var byStation = protection != null;
            var named = chests.Count(c => set.MatchChest(c.Name).Count > 0);

            var (moved, full) = await FillNamedChests(player, chests, set);
            protection?.End();
            var stacked = batch.Stacked;
            if (byStation) stacked += await StackTheRest(player, batch.Chests, set);

            game.Log($"player {player}, {(byStation ? "station" : "quick stack")}, {chests.Count} chests, {named} named: " +
                     string.Concat(moved.Select(m => $"{m.Category} {m.Count}, ")) + $"stacked {stacked}");
            if (!byStation && named == 0) return;   // the game did it all, as without the mod

            if (Messages.Sorted(language(), moved, stacked) is { } text) game.Tell(player, text);
            if (tellFull?.Invoke() != false && Messages.Full(language(), full) is { } warning) game.Tell(player, warning);
            if (byStation) WarnAboutUncategorised(player, set);
        }
        catch (Exception e)
        {
            game.Log($"sorting for player {player} failed: {e}");
        }
        finally
        {
            protection?.End();
            _busy.Remove(player);
        }
    }

    private async Task<(List<(string Category, int Count)> Moved, List<(string Category, string Item, int Count)> Full)> FillNamedChests(uint player, List<ChestInfo> chests, CategorySet set)
    {
        var moved = new List<(string, int)>();
        var full = new List<(string, string, int)>();
        foreach (var plan in SortPlanner.Plan(Bag(player), chests, set))
        {
            var left = plan.Stack;
            var isFull = true;
            foreach (var target in plan.Targets)
            {
                var (count, noRoom) = await game.Move(player, left, target.Chest);
                if (count > 0) moved.Add((target.Category, count));
                left = left with { Count = left.Count - count };
                if (left.Count <= 0) break;
                isFull &= noRoom;
            }
            if (left.Count > 0 && isFull) full.Add((plan.Targets[0].Category, game.ItemName(left.Item), left.Count));
        }
        return (moved, full);
    }

    private async Task<int> StackTheRest(uint player, List<uint> chests, CategorySet set)
    {
        var stacked = 0;
        foreach (var chest in chests)
        {
            var rest = SortPlanner.ToProtect(Bag(player), set);
            if (rest.Count == 0) break;
            if (rest.Any(item => game.Holds(chest, item))) stacked += await game.QuickStack(player, chest);
        }
        return stacked;
    }

    private void WarnAboutUncategorised(uint player, CategorySet set)
    {
        var items = _warned.Fresh(player, Bag(player).Select(s => s.Item).Where(i => !set.IsCategorised(i)));
        var names = items.Select(game.ItemName).ToList();
        if (Messages.Uncategorised(language(), names) is not { } text) return;
        game.Tell(player, text);
        game.Log($"no category for: {string.Join(", ", names)}");
    }

    private sealed class Batch
    {
        public List<uint> Chests { get; } = [];
        public int Stacked { get; set; }
    }

    private sealed record Protection(IReadOnlyList<IDisposable> Rules, TimeSpan Until)
    {
        public void End()
        {
            foreach (var rule in Rules) rule.Dispose();
        }
    }
}
