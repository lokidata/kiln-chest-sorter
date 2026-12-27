#pragma warning disable KILN121   // asked in Look
using System.Diagnostics;
using Kiln;
using KilnChestSorter.Logic;
using Texts = KilnChestSorter.Logic.Texts;

namespace KilnChestSorter.Find;

/// <summary>In a player's game: the key opens the find window, and the chests it leads to are shown.</summary>
internal sealed class Finder : IDisposable
{
    private readonly Logger _log;
    private readonly ModConfig<FindSettings> _settings;
    private readonly ChestLights _lights;
    private readonly KeyBinding _key;
    private readonly FindWindow _window;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Func<uint, bool> _askCategories;
    private readonly Func<bool> _askChests;
    private volatile FindWish? _wish;
    private uint _revision;   // main thread

    /// <summary>Runs in <c>OnLoad</c> in a player's game.</summary>
    /// <param name="id">The mod's id.</param>
    /// <param name="log">The mod's log.</param>
    /// <param name="askCategories">Asks the server for its categories, given the known revision; false when it cannot answer.</param>
    /// <param name="askChests">Asks the server for the players' chests; false when it cannot answer.</param>
    public Finder(string id, Logger log, Func<uint, bool> askCategories, Func<bool> askChests)
    {
        (_log, _askCategories, _askChests) = (log, askCategories, askChests);
        _settings = Config.Register<FindSettings>(ConfigKind.Client, "find");
        _lights = new ChestLights(new ChestSigns(() => _settings.Value));
        _window = new FindWindow(wish => Client.Post(() => Ask(wish)), () => Client.Post(() => _askChests()));
        _key = KeyBindings.Register($"{id}.find", "F10", () => Client.Post(Toggle), Texts.In(Game.Language)["find.key"]);
        Client.Tick += OnTick;
        Network.Disconnected += OnDisconnected;
    }

    public void Dispose()
    {
        Client.Tick -= OnTick;
        Network.Disconnected -= OnDisconnected;
        _key.Dispose();
        _window.Dispose();
        _lights.Stop();
    }

    /// <summary>The server's categories came. Any thread.</summary>
    public void Categories(CategoriesMessage message) => Client.Post(() =>
    {
        _revision = message.Revision;
        _window.Categories(message.Allowed ? message.ToSet() : null, isAnswer: true);
        _log.Info($"find: {message.Categories.Count} categories from the server{(message.Allowed ? "" : ", not allowed")}");
    });

    /// <summary>The players' chests came. Any thread.</summary>
    public void Chests(ChestsMessage message) => Client.Post(() => Look(message.Chests));

    private void OnTick(in TickInfo tick) => _lights.Step(_clock.Elapsed);

    // Another server has other categories and chests.
    private void OnDisconnected(NetPeer peer) => Client.Post(() =>
    {
        (_revision, _wish) = (0, null);
        _window.Categories(null, isAnswer: false);
        _window.Chests([]);
        _lights.Stop();
    });

    private void Toggle()
    {
        if (!_window.IsOpen)
        {
            if (!Client.InGame) return;
            if (!_askCategories(_revision)) _window.Categories(null, isAnswer: true);
            _askChests();   // for the names
        }
        _window.Toggle();
    }

    private void Ask(FindWish wish)
    {
        _wish = wish;
        if (_askChests()) return;
        _wish = null;
        Hud.Toast(Texts.In(Game.Language)["find.no_server"], ToastKind.Warning);
    }

    private void Look(IReadOnlyList<uint> players)
    {
        if (!Capabilities.Is(ClientItems.ReadCapability) || ClientItems.Position(Client.LocalPlayer) is not { } player)
        {
            _log.Info($"find: the chests cannot be read now: {Capabilities.Why(ClientItems.ReadCapability)}");
            return;
        }
        var now = _settings.Value;
        var near = ChestLights.Near(ChestFinder.Allowed(ClientChests.Around(player), players.ToHashSet()), now.Metres);
        _window.Chests(near);
        if (_wish is not { } wish) return;
        _wish = null;
        var found = wish.Chests(near);
        var shown = _lights.Show(found, TimeSpan.FromSeconds(now.Seconds), _clock.Elapsed);
        _log.Info($"find: {players.Count} chests of players, {near.Count} within {now.Metres} m, {found.Count} for \"{wish.Name}\", {shown} shown");
        if (found.Count == 0) Hud.Toast(Texts.In(Game.Language)["find.none_near"].Replace("{0}", wish.Name), ToastKind.Warning);
    }
}

/// <summary>What a player wants to be shown.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Chests">Picks its chests among the players' chests nearby.</param>
internal sealed record FindWish(string Name, Func<IReadOnlyList<NearbyChest>, IReadOnlyList<NearbyChest>> Chests);
