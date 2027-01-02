using Kiln;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Locks;

/// <summary>
/// The locks between the server and a player's game. The game sends the slot under the mouse when the key is pressed, and
/// marks the slots the server names, nothing else: a mark always means that the slot is protected.
/// </summary>
internal sealed class LockLink : IDisposable
{
    private static readonly SlotMark Mark = new(Color.FromRgba(0xf0c35aff));

    private const long BlinkMs = 100;

    // The window that asks before an item is dismantled draws it in a slot twice as wide as the bag's. An item that moves
    // between a chest and the bag is drawn 1.3 times as wide.
    private const float WindowSlot = 1.5f;

    private readonly Logger _log;
    private readonly Func<InventoryScreen?> _screen;
    private readonly Func<long> _now;
    private readonly Func<HudScreen> _hud;
    private readonly Func<IReadOnlyList<float>> _widths;
    private readonly NetChannel _channel;
    private readonly OwnKey? _key;
    private readonly Lock _gate = new();
    private volatile HashSet<ulong> _marked = [];
    private IDisposable? _marks;
    private long _selectedAt;
    private (long At, bool Asks) _asked = (-1, false);   // render thread

    /// <summary>Runs in <c>OnLoad</c>, on a server and in a player's game.</summary>
    /// <param name="id">The mod's id.</param>
    /// <param name="log">The mod's log.</param>
    /// <param name="toggle">Server, tick thread: a player pressed the key over a slot.</param>
    /// <param name="screen">Player's game: the bag or chest that is open.</param>
    /// <param name="now">Player's game: a clock in milliseconds.</param>
    /// <param name="hud">Player's game: the game's screen.</param>
    /// <param name="widths">Player's game: how wide the slots are that the game draws.</param>
    public LockLink(string id, Logger log, Action<EntityId, ulong> toggle, Func<InventoryScreen?>? screen = null, Func<long>? now = null,
        Func<HudScreen>? hud = null, Func<IReadOnlyList<float>>? widths = null)
    {
        (_log, _screen, _now) = (log, screen ?? (() => Ui.Inventory.Screen), now ?? (() => Environment.TickCount64));
        _hud = hud ?? (() => Ui.Screens.Current.Hud);
        _widths = widths ?? SlotWidths;
        _channel = Network.Channel($"{id}:locks", "1", required: false)
            .Register<ToggleLock>((message, context) => toggle(context.Player, message.Slot), NetDirection.ToServer)
            .Register<LockedSlots>((message, _) => Show(message.Slots), NetDirection.ToClient);
        if (Mods.Side != ModSide.Client) return;
        Network.Disconnected += OnDisconnected;
        _key = new OwnKey("lock.key", name =>
        {
            var key = KeyBindings.Register($"{id}.lock-slot", "L", OnKey, name);
            key.OnGameScreens = true;
            key.Consume = false;   // the game's own text fields do not say that somebody types
            return key;
        });
    }

    /// <summary>Server: true when the player's game has this mod.</summary>
    public bool Reaches(EntityId player) => Network.PeerOf(player)?.HasChannel(_channel.Name) == true;

    /// <summary>Server: has the player's game mark these slots and no others.</summary>
    public bool Send(EntityId player, IReadOnlyList<ulong> slots) => Reaches(player) && _channel.SendTo(player, new LockedSlots(slots));

    public void Dispose()
    {
        if (_key != null) Network.Disconnected -= OnDisconnected;
        _key?.Dispose();
        _channel.Dispose();
        Show([]);
    }

    private void OnDisconnected(NetPeer peer) => Show([]);

    private void OnKey()
    {
        if (!Capabilities.Is(Ui.Inventory.MarkCapability)) return;   // a slot that cannot be marked is not locked
        if (SlotToLock() is not { } id) return;
        if (!_channel.SendToServer(new ToggleLock(id))) _log.Info($"locks: this server does not take a lock of slot {new SlotId(id)}");
    }

    /// <summary>Player's game: the slot the key takes, the one under the mouse.</summary>
    internal ulong? SlotToLock() =>
        _screen() != null && !IsRenaming() && !AsksAboutItem() && Ui.Inventory.Hovered is { InventoryPage.IsNone: false } slot ? SlotOf(slot) : null;

    /// <summary>Player's game: marks these slots and no others.</summary>
    internal void Show(IReadOnlyList<ulong> slots)
    {
        lock (_gate)
        {
            _marked = [.. slots];
            if (slots.Count == 0)
            {
                _marks?.Dispose();
                _marks = null;
            }
            else if (_marks == null && Capabilities.Is(Ui.Inventory.MarkCapability))
            {
                _marks = Ui.Inventory.MarkWhen(slot => _marked.Contains(SlotOf(slot)) && ShowsMarks() ? Mark : null);   // render thread
            }
        }
    }

    // The action bar has marks, and the bag and chests, where the key works. A station has none: its window to choose what it
    // makes is drawn over the bag, and nothing sure tells that it is open.
    private bool ShowsMarks() => _hud() == HudScreen.InGame || _screen() != null && !IsRenaming(BlinkMs) && !AskedAboutItem();

    // The game's window to rename a chest is no screen of its own. What tells it: no slot is selected then, while an open chest
    // always has one. The key asks at once: it is a letter of the name. Marks wait, as the game selects none for a frame at times.
    private bool IsRenaming(long wait = 0)
    {
        if (_screen()?.Kind != InventoryScreenKind.Chest) return false;
        var now = _now();
        if (Ui.Inventory.Selected == null) return now - Volatile.Read(ref _selectedAt) >= wait;
        Volatile.Write(ref _selectedAt, now);
        return false;
    }

    // The game's window that asks before an item is destroyed is no screen and no popup for Kiln, and a slot of the bag stays
    // selected and under the mouse. What tells it: the larger slot it draws the item in.
    private bool AsksAboutItem()
    {
        var widths = _widths();
        return widths.Count > 0 && widths.Max() >= WindowSlot * widths.Order().ElementAt(widths.Count / 2);
    }

    // The same for the marks, which are asked for one by one: each read copies every slot.
    private bool AskedAboutItem()
    {
        var now = _now();
        if (_asked.At != now) _asked = (now, AsksAboutItem());
        return _asked.Asks;
    }

    private static IReadOnlyList<float> SlotWidths() =>
        Capabilities.Is(Ui.Values.SlotsCapability) && Ui.Values.Slots().Snapshot is { } drawn
            ? [.. drawn.Slots.Select(s => s.OuterUi?.Width ?? 0).Where(w => w > 0)]
            : [];

    private static ulong SlotOf(VisibleSlot slot) => slot.InventoryPage.Value | (ulong)slot.SlotIndex << 32;
}
