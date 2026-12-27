#pragma warning disable KILN121   // ChestSorterMod.Start asks for these capabilities once, before anything runs
using Kiln;
using KilnChestSorter.Logic;
using KilnChestSorter.Popups;

namespace KilnChestSorter;

/// <summary>The game through Kiln's services. Tick thread only.</summary>
/// <param name="log">The mod's log.</param>
/// <param name="translate">An item's name in the language of the messages; null when it is not known.</param>
/// <param name="config">The settings now.</param>
/// <param name="ownPopup">Has a player's own game draw a popup; false when that game does not.</param>
/// <param name="popupSeconds">How long a player wants popups to stay.</param>
internal sealed class KilnGame(Logger log, Func<uint, string?>? translate = null, Func<SorterConfig>? config = null,
    Func<EntityId, PlayerMessage, bool>? ownPopup = null, Func<EntityId, int>? popupSeconds = null) : IGame
{
    public IReadOnlyList<BagStack> Bag(uint player)
    {
        var entity = new EntityId(player);
        var bars = ActionBars(entity) ?? [];
        return [.. (Items.Read(entity)?.Slots ?? [])
            .Where(s => !s.IsEmpty && !s.IsEquipped && s.Category == InventoryCategory.Generic && !bars.Contains(s.Slot.Inventory.Value))
            .Select(s => new BagStack(s.Slot.Value, s.Item.Value, s.Count))];
    }

    public string? ChestName(uint chest) => Items.ContainerName(new EntityId(chest));

    public bool Holds(uint chest, uint item) => Items.Read(new EntityId(chest))?.Count(new ItemId(item)) > 0;

    public IDisposable? Protect(uint player, uint item)
    {
        try
        {
            return Items.Transfers.KeepItem(new ItemId(item), new EntityId(player), TransferKinds.QuickStack);
        }
        catch (KilnUnavailableException e)
        {
            log.Warn($"cannot protect {ItemName(item)} from the station: {e.Message}");   // 256 rules are active, for example
            return null;
        }
    }

    public async Task<Moved> Move(uint player, BagStack stack, uint chest)
    {
        var result = await Items.Move(new EntityId(player), new SlotId(stack.Slot), new EntityId(chest));
        if (!result.Succeeded && result.Status != ItemsStatus.NoRoom) log.Info($"{ItemName(stack.Item)} stays in the bag: {result}");
        return new Moved(result.Done, result.Status is ItemsStatus.NoRoom or ItemsStatus.Partial);
    }

    public async Task<int> QuickStack(uint player, uint chest)
    {
        var result = await Items.QuickStack(new EntityId(player), new EntityId(chest));
        return result.Done;
    }

    public string ItemName(uint item)
    {
        var id = new ItemId(item);
        return translate?.Invoke(item) ?? Items.DisplayName(id) ?? Items.All.FirstOrDefault(i => i.Id == id)?.DisplayName ?? id.ToString();
    }

    public void Tell(uint player, PlayerMessage message)
    {
        var style = (config?.Invoke() ?? new SorterConfig()).Messages;
        Delivery.Send(style, () => ShowPopup(new EntityId(player), message), () => WriteChat(player, message.Text));
    }

    private bool ShowPopup(EntityId player, PlayerMessage message)
    {
        if (ownPopup?.Invoke(player, message) == true) return true;
        if (!Capabilities.Is(Notices.Capability) || !Notices.CanShow(player)) return false;   // no Kiln, or an old one
        var result = Notices.Show(player, message.Popup, message.IsWarning ? ToastKind.Warning : ToastKind.Success,
            popupSeconds?.Invoke(player) ?? PopupSettings.DefaultSeconds, chatFallback: false);
        if (!result.Ok) log.Info($"the chat instead of a popup: {result}");
        return result.Ok;
    }

    private void WriteChat(uint player, string text)
    {
        if (!Capabilities.Is("kiln.chat") || !Chat.Tell(new EntityId(player), text)) log.Info($"the chat is off, player {player} did not get: {text}");
    }

    public void Log(string text) => log.Info(text);

    // Kiln refuses to move from the two action bar pages, but its slots do not say which pages these are.
    // Null while they are not known.
    internal static uint[]? ActionBars(EntityId player)
    {
        if (Reflected.Component(player, "SlotSelection") is not { } selection) return null;
        return [selection.Get<uint>("actionbarEntityIds[0].id"), selection.Get<uint>("actionbarEntityIds[1].id")];
    }
}
