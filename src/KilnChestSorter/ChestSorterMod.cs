using System.Diagnostics;
using System.Runtime.CompilerServices;
using Kiln;
using Kiln.Testing;
using KilnChestSorter.Find;
using KilnChestSorter.InGame;
using KilnChestSorter.Locks;
using KilnChestSorter.Logic;
using KilnChestSorter.Panel;
using KilnChestSorter.Popups;

namespace KilnChestSorter;

/// <summary>Entry point: connects <see cref="Sorter"/> to the game's events once the world is live.</summary>
public sealed class ChestSorterMod : Mod
{
    private const string FileName = "categories.json";
    private const string ChestsortFile = "chestsort_categories.json";
#if !ENGLISH_ONLY
    private const string NamesService = "https://assets.kiln.nexus/v1/names/latest/";
#endif
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(2), FollowBagsEvery = TimeSpan.FromSeconds(1);

    // What sorting needs. Not in the manifest: Kiln would not load the mod in a player's game, which draws popups only.
    private static readonly string[] Needs = ["kiln.items", "kiln.spawn", "items.names", "items.move", "items.transfer", "kiln.players", "kiln.saves"];

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private ModConfig<SorterConfig> _config = null!;
    private OwnPopups? _popups;
    private LockLink? _link;
    private Finder? _finder;
    private FindLink? _findLink;
    private FindDesk? _desk;
    private SlotLocks? _locks;
    private CategoryStore? _store;
    private Sorter? _sorter;
#if !ENGLISH_ONLY
    private HttpClient? _http;
#endif
    private InLanguage? _panel, _page;   // their titles are the same for everyone
    private Action? _panelChanged;
    private CategoryWindow? _window;
    private TimeSpan _refreshed, _followed;
    private IReadOnlyList<ItemName> _items = [];

    public override void OnLoad()
    {
        _config = Config.Register<SorterConfig>();
        _popups = new OwnPopups(Context.Info.Id, Log);
        _link = new LockLink(Context.Info.Id, Log, OnLockKey);
        if (Mods.Side == ModSide.Client) _finder = new Finder(Context.Info.Id, Log, known => _findLink!.AskCategories(known), () => _findLink!.AskChests());
        _findLink = new FindLink(Context.Info.Id, () => _desk, player => Permissions.Has(player, CategoryMenu.ViewRight), m => _finder?.Categories(m), m => _finder?.Chests(m));
        if (Lifecycle.Phase == ServerPhase.Running) Start();   // a hot load
    }

    public override void OnUnload()
    {
        _panel?.Dispose();
        _sorter?.Stop();
        _locks?.Stop();
        _link?.Dispose();
#if !ENGLISH_ONLY
        _http?.Dispose();
#endif
        _finder?.Dispose();
        _findLink?.Dispose();
        _popups?.Dispose();
    }

    [Subscribe]
    private void OnServerStarted(ServerStartedEvent e) => Start();

    private void Start()
    {
        if (_sorter != null)
        {
            _sorter.Stop();   // a player's game hosts another world
            _locks!.Stop();
            return;
        }
        if (Needs.Where(n => !Capabilities.Is(n)).ToList() is { Count: > 0 } missing)
        {
            Log.Warn($"inactive: this Kiln or game version lacks {string.Join(", ", missing)}");
            return;
        }
        if (Conflict.Find(Modules()) is { } dll)
        {
            Log.Warn($"inactive: {dll} is loaded and sorts chests too. Remove it and restart the server to use this mod.");
            return;
        }

        _store = new CategoryStore(Path.Combine(Context.DataDirectory, FileName), ServerFile(ChestsortFile), Defaults.Categories, KnownItems,
            text => Log.Info(text), text => Log.Error(text));
        _store.Start();
        var names = TranslatedNames();
        _ = names.Load(ChatLanguage());   // there before the first message
        var game = new KilnGame(Log, item => names.Name(ChatLanguage(), item), () => _config.Value, _popups!.Show, _popups!.SecondsOf);
        _locks = new SlotLocks(new KilnLockGame(Log, _link!.Send, player => game.Tell(player, Messages.LockRefused(_config.Value.Language))));
        _desk = new FindDesk(() => _store.Current, FindLink.PlayerChests);
        _sorter = new Sorter(game, () => _store.Current, () => _config.Value.Language, _locks.IsLocked, () => _config.Value.FullChests);

        Events.On<InteractEvent>(OnInteract, EventPriority.Monitor);
        Events.On<InventoryTransferEvent>(OnTransfer);
        Events.On<PlayerLeftEvent>(e =>
        {
            _sorter.PlayerLeft(e.Player.Entity.Value);
            _locks.Left(e.Player.Entity.Value);
            _window?.Left(e.Player.Entity);
        });
        Context.Tick.Post += OnPost;
        if (Mods.IsLoaded("kilnwarden")) StartPanel(names);
        _window = CategoryMenu.Start(_store, names, ChatLanguage, out _page, () => _panelChanged?.Invoke(), text => Log.Info(text));
        if (_window == null) Log.Info("no page in Kiln menu > Server: this Kiln has no server windows here");
        _config.Changed += _ =>
        {
            _panel?.Refresh();
            _page?.Refresh();
        };
        Log.Info($"active, messages in {_config.Value.Language}");
    }

    // A method of its own: the types of the panel are only loaded when it runs.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void StartPanel(ItemNames names) =>
        _panel = new InLanguage(ChatLanguage, language => CategoryPanel.Start(Context.Info.Id, _store!, names, language, out _panelChanged));

#if ENGLISH_ONLY
    private ItemNames TranslatedNames() => new("", _ => Task.FromResult(""), () => false, text => Log.Info(text));
#else
    private ItemNames TranslatedNames()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 8 << 20 };
        return new ItemNames(Path.Combine(Context.DataDirectory, "names"), language => _http.GetStringAsync($"{NamesService}{language}.json"),
            () => _config.Value.DownloadItemNames, text => Log.Info(text));
    }
#endif

    private string ChatLanguage() => Languages.Code(_config.Value.Language);

    /// <summary>Runs on the live mod: <c>kiln test kiln-chest-sorter</c>.</summary>
    [KilnTest]
    public async Task The_running_mod_knows_the_items_of_its_categories(TestContext t) =>
        await t.Until(() => _store != null && Items.All.Count(i => _store.Current.IsCategorised(i.Id.Value)) > 1000,
            TimeSpan.FromSeconds(10), "the categories to hold the game's items");

    /// <summary>The page in Kiln menu > Server is offered, and its right is one a server owner can give.</summary>
    [KilnTest]
    public void The_page_in_game_is_offered(TestContext t)
    {
        Kiln.Testing.Assert.True(_window != null, "the page is not offered");
        Kiln.Testing.Assert.True(Permissions.Find(CategoryMenu.EditRight) is { }, "its right is not declared");
    }

    /// <summary>The find window only leads to these. The lists are for a reader: another kind of chest may need a rule.</summary>
    [KilnTest]
    public void The_chests_of_the_bases_are_told_from_their_other_containers(TestContext t)
    {
        var chests = FindLink.PlayerChests().ToHashSet();
        foreach (var kind in FindLink.InBases().GroupBy(c => (c.Template, IsChest: chests.Contains(c.Id))).OrderBy(g => g.Key.Template))
            t.Log.Info($"{(kind.Key.IsChest ? "chest" : "other")}: {kind.Key.Template ?? "?"} x{kind.Count()}");
        Kiln.Testing.Assert.True(Capabilities.Is("stations.read") && Capabilities.Is(Items.InventoryKindsCapability), "the bases cannot be read");
        Kiln.Testing.Assert.True(Permissions.Find(CategoryMenu.ViewRight) is { }, "the right to look is not declared");
    }

    // The game registers its items some time after the world is live, so the list is empty at first.
    private IReadOnlyList<ItemName> KnownItems()
    {
        var all = Items.All;
        if (all.Count != _items.Count) _items = [.. all.Select(i => new ItemName(i.Id.Value, i.Name, i.DisplayNameSource == DisplayNameSource.Derived ? "" : i.DisplayName))];
        return _items;
    }

    private void OnLockKey(EntityId player, ulong slot)
    {
        if (_locks == null) return;   // inactive
        _locks.Toggle(player.Value, slot);
        Log.Info($"player {player.Value}: slot {new SlotId(slot)} is {(_locks.IsLocked(player.Value, slot) ? "locked" : "not locked")}");
    }

    private void OnInteract(InteractEvent e)
    {
#pragma warning disable KILN121   // asked in Start
        if (e.ByPlayer && e.Kind == InteractionKinds.Other && Sorter.IsQuickStackStation(Spawn.Inspect(e.Host)?.TemplateName))
            _sorter!.StationUsed(e.Guest.Value);
#pragma warning restore KILN121
    }

    private void OnTransfer(InventoryTransferEvent e)
    {
        if (e is { Kind: TransferKind.QuickStack, ByMod: false, Canceled: false } && !e.Player.IsNone && e.From == e.Player)
            _sorter!.Transferred(e.Player.Value, e.To.Value, e.Moved);
    }

    private void OnPost(in TickInfo tick)
    {
        if (!Lifecycle.IsServerRunning) return;   // a player's game that hosted a world before
        var now = _clock.Elapsed;
        if (now - _refreshed >= RefreshEvery)
        {
            _refreshed = now;
            if (_store!.Refresh()) _panelChanged?.Invoke();
        }
        if (now - _followed >= FollowBagsEvery)
        {
            _followed = now;
            // Without the mod in their game players could not see or undo a lock, so theirs wait until it is back.
#pragma warning disable KILN121   // asked in Start
            foreach (var player in Players.Connected.Where(p => _link!.Reaches(p.Entity))) _locks!.Refresh(player.Entity.Value);
#pragma warning restore KILN121
        }
        _sorter!.Step(now);
    }

    // chestsort keeps its file next to the server's executable.
    private static string ServerFile(string name) => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? ".", name);

    private static IEnumerable<string> Modules()
    {
        using var process = Process.GetCurrentProcess();
        return [.. process.Modules.Cast<ProcessModule>().Select(m => m.ModuleName)];
    }
}
