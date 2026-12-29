using Kiln;
using KilnChestSorter.Logic;
using Texts = KilnChestSorter.Logic.Texts;

namespace KilnChestSorter.Locks;

/// <summary>
/// The locks between the server and a player's game. The game sends the slot under the mouse when the key is pressed, and
/// marks the slots the server names, nothing else: a mark always means that the slot is protected.
/// </summary>
internal sealed class LockLink : IDisposable
{
    private static readonly SlotMark Mark = new(Color.FromRgba(0xf0c35aff));

    private readonly Logger _log;
    private readonly Func<InventoryScreen?> _screen;
    private readonly NetChannel _channel;
    private readonly KeyBinding? _key;
    private readonly Lock _gate = new();
    private volatile HashSet<ulong> _marked = [];
    private IDisposable? _marks;

    /// <summary>Runs in <c>OnLoad</c>, on a server and in a player's game.</summary>
    /// <param name="id">The mod's id.</param>
    /// <param name="log">The mod's log.</param>
    /// <param name="toggle">Server, tick thread: a player pressed the key over a slot.</param>
    /// <param name="screen">Player's game: the bag or chest that is open.</param>
    public LockLink(string id, Logger log, Action<EntityId, ulong> toggle, Func<InventoryScreen?>? screen = null)
    {
        (_log, _screen) = (log, screen ?? (() => Ui.Inventory.Screen));
        _channel = Network.Channel($"{id}:locks", "1", required: false)
            .Register<ToggleLock>((message, context) => toggle(context.Player, message.Slot), NetDirection.ToServer)
            .Register<LockedSlots>((message, _) => Show(message.Slots), NetDirection.ToClient);
        if (Mods.Side != ModSide.Client) return;
        Network.Disconnected += OnDisconnected;
        _key = KeyBindings.Register($"{id}.lock-slot", "L", OnKey, Texts.In(Game.Language)["lock.key"]);
        _key.OnGameScreens = true;
        _key.Consume = false;   // the game's own text fields do not say that somebody types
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
        if (!CanLock || Ui.Inventory.Hovered is not { } slot || slot.InventoryPage.IsNone) return;
        var id = SlotOf(slot);
        if (!_channel.SendToServer(new ToggleLock(id))) _log.Info($"locks: this server does not take a lock of slot {new SlotId(id)}");
    }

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
                _marks = Ui.Inventory.MarkWhen(slot => CanLock && _marked.Contains(SlotOf(slot)) ? Mark : null);   // render thread
            }
        }
    }

    // The bag or a chest is open, with nothing over it: the game draws the bag behind its window to rename a chest too, where
    // the key is a letter of the name and marks would be over the window.
    private bool CanLock => _screen() != null;

    private static ulong SlotOf(VisibleSlot slot) => slot.InventoryPage.Value | (ulong)slot.SlotIndex << 32;
}
