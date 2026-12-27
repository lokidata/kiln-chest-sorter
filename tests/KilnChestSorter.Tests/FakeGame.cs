using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

/// <summary>Bags and chests in memory. A chest holds <c>Room</c> more items; a quick stack fills only what a chest already holds.</summary>
internal sealed class FakeGame : IGame
{
    public sealed class Chest
    {
        public string? Name;
        public int Room = int.MaxValue;
        public Dictionary<uint, int> Items = [];
    }

    public readonly Dictionary<uint, List<BagStack>> Bags = [];
    public readonly Dictionary<uint, Chest> Chests = [];
    public readonly HashSet<(uint Player, uint Item)> Protected = [];
    public readonly HashSet<(uint Player, ulong Slot)> Locked = [];   // the game keeps these too, by a rule of Kiln
    public readonly List<(uint Player, string Text)> Told = [];
    public readonly List<string> Logged = [];
    public TaskCompletionSource? Gate;
    public bool ProtectionFails;
    public bool MovesThrow;
    public bool MovesAreRefused;

    public IReadOnlyList<BagStack> Bag(uint player) => Bags.TryGetValue(player, out var bag) ? [.. bag] : [];
    public string? ChestName(uint chest) => Chests[chest].Name;
    public bool Holds(uint chest, uint item) => Chests[chest].Items.ContainsKey(item);
    public string ItemName(uint item) => $"item{item}";
    public void Tell(uint player, PlayerMessage message) => Told.Add((player, message.Text));
    public void Log(string text) => Logged.Add(text);

    public IDisposable? Protect(uint player, uint item)
    {
        if (ProtectionFails) return null;
        Assert.True(Protected.Add((player, item)), "protected twice");
        return new Rule(() => Protected.Remove((player, item)));
    }

    public async Task<Moved> Move(uint player, BagStack stack, uint chest)
    {
        if (Gate != null) await Gate.Task;
        if (MovesThrow) throw new InvalidOperationException("broken");
        if (MovesAreRefused) return new Moved(0, false);
        var moved = Put(player, stack, chest);
        return new Moved(moved, moved < stack.Count);
    }

    public Task<int> QuickStack(uint player, uint chest) =>
        Task.FromResult(Bag(player).Where(s => Holds(chest, s.Item) && !Protected.Contains((player, s.Item)) && !Locked.Contains((player, s.Slot))).Sum(s => Put(player, s, chest)));

    private int Put(uint player, BagStack stack, uint chest)
    {
        var bag = Bags[player];
        var at = bag.FindIndex(s => s.Slot == stack.Slot);
        var target = Chests[chest];
        var moved = Math.Min(bag[at].Count, target.Room);
        if (moved == 0) return 0;
        target.Room -= moved;
        target.Items[stack.Item] = target.Items.GetValueOrDefault(stack.Item) + moved;
        if (moved == bag[at].Count) bag.RemoveAt(at);
        else bag[at] = bag[at] with { Count = bag[at].Count - moved };
        return moved;
    }

    private sealed class Rule(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}
