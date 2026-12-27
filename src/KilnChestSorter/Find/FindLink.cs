#pragma warning disable KILN121   // asked in InBases
using System.Diagnostics;
using Kiln;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Find;

/// <summary>Between the find window in a player's game and the server.</summary>
internal sealed class FindLink : IDisposable
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly NetChannel _channel;

    /// <summary>Runs in <c>OnLoad</c>, on a server and in a player's game.</summary>
    /// <param name="id">The mod's id.</param>
    /// <param name="desk">Server: answers; null while the mod does nothing.</param>
    /// <param name="mayView">Server: a player may see the categories.</param>
    /// <param name="categories">Player's game: the categories came.</param>
    /// <param name="chests">Player's game: the players' chests came.</param>
    public FindLink(string id, Func<FindDesk?> desk, Func<EntityId, bool> mayView, Action<CategoriesMessage> categories, Action<ChestsMessage> chests) =>
        _channel = Network.Channel($"{id}:find", "1", required: false)
            .Register<AskCategories>((ask, context) =>
            {
                if (desk()?.Categories(ask.Known, mayView(context.Player)) is { } answer) _channel!.SendTo(context.Player, answer);
            }, NetDirection.ToServer)
            .Register<AskChests>((_, context) =>
            {
                if (desk() is { } open) _channel!.SendTo(context.Player, open.Chests(mayView(context.Player), _clock.Elapsed));
            }, NetDirection.ToServer)
            .Register<CategoriesMessage>((message, _) => categories(message), NetDirection.ToClient)
            .Register<ChestsMessage>((message, _) => chests(message), NetDirection.ToClient);

    /// <summary>Player's game: false when the server does not have this part of the mod.</summary>
    public bool AskCategories(uint known) => _channel.SendToServer(new AskCategories(known));

    /// <summary>Player's game: false when the server does not have this part of the mod.</summary>
    public bool AskChests() => _channel.SendToServer(new AskChests());

    public void Dispose() => _channel.Dispose();

    /// <summary>Server, tick thread: the chests of every base. Those of the world are for the players to discover.</summary>
    public static IReadOnlyList<uint> PlayerChests() => [.. InBases().Where(c => ChestFinder.IsChest(c.Template, c.Name)).Select(c => c.Id)];

    /// <summary>Server, tick thread: every container of a base, with the name of its kind and the one a player gave it.</summary>
    internal static IReadOnlyList<(uint Id, string? Template, string? Name)> InBases()
    {
        if (!Capabilities.Is("stations.read") || !Capabilities.Is(Items.InventoryKindsCapability)) return [];
        return [.. Bases.All.SelectMany(b => Bases.Chests(b.Id)).Distinct().Select(c => (c.Value, Spawn.Inspect(c)?.TemplateName, Items.ContainerName(c)))];
    }
}
