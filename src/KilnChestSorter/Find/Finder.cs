#pragma warning disable KILN121   // asked in Look
using System.Diagnostics;
using Kiln;
using KilnChestSorter.Logic;
using Texts = KilnChestSorter.Logic.Texts;

namespace KilnChestSorter.Find;

/// <summary>In a player's game: the key that finds chests.</summary>
internal sealed class Finder : IDisposable
{
    private readonly Logger _log;
    private readonly ModConfig<FindSettings> _settings;
    private readonly ChestLights _lights;
    private readonly KeyBinding _key;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>Runs in <c>OnLoad</c> in a player's game.</summary>
    public Finder(string id, Logger log)
    {
        _log = log;
        _settings = Config.Register<FindSettings>(ConfigKind.Client, "find");
        _lights = new ChestLights(new ChestSigns(() => _settings.Value, text => log.Info(text)));
        _key = KeyBindings.Register($"{id}.find", "F10", () => Client.Post(Look), Texts.In(Game.Language)["find.key"]);
        Client.Tick += OnTick;
    }

    public void Dispose()
    {
        Client.Tick -= OnTick;
        _key.Dispose();
        _lights.Stop();
    }

    private void OnTick(in TickInfo tick) => _lights.Step(_clock.Elapsed);

    private void Look()
    {
        if (!Capabilities.Is(ClientItems.ReadCapability) || ClientItems.Position(Client.LocalPlayer) is not { } player)
        {
            _log.Info($"find: the chests cannot be read now ({Capabilities.Why(ClientItems.ReadCapability)})");
            return;
        }
        var now = _settings.Value;
        var all = ClientChests.Around(player);
        var near = ChestLights.Near(all, now.Metres);
        var shown = _lights.Show(near, TimeSpan.FromSeconds(now.Seconds), _clock.Elapsed);
        _log.Info($"find: {all.Count} containers loaded, {near.Count} within {now.Metres} m, {shown} shown; " +
                  $"outlines {Ui.World.OutlinesAvailable}, through walls {Ui.World.ThroughWallsAvailable}, labels {Capabilities.Is("markers.world")}");
        foreach (var chest in near.Take(ChestLights.Most))
            _log.Info($"find: {chest.Id} \"{chest.Name}\", {chest.Distance:0.0} m, {chest.Items.Count} kinds of items");
    }
}
