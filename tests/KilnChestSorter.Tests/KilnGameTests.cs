using Kiln;
using Kiln.TestKit;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

/// <summary>What the mod reads of a real player, on the test kit's world: a chest that plays the player has none of it.</summary>
public sealed class KilnGameTests : IDisposable
{
    private readonly KilnHarness _kiln = new();
    private readonly FakePlayer _ada;
    private readonly ItemId _logs;
    private readonly KilnGame _game = new(null!);

    public KilnGameTests()
    {
        _logs = _kiln.Items.AddItem("Material_T1_Wood_Logs", 10);
        _ada = _kiln.Players.Join("Ada");
        _kiln.Step(2);
    }

    public void Dispose() => _kiln.Dispose();

    [Fact]
    public void The_two_action_bar_pages_are_not_part_of_the_bag()
    {
        _ada.Inventory.Put(_logs, 400);   // 40 stacks: every slot of the five pages
        _kiln.Run(() =>
        {
            var pages = Items.Read(_ada.Entity)!.Slots.Select(s => s.Slot.Inventory.Value).Distinct().ToList();
            Assert.Equal(5, pages.Count);
            var selection = new byte[GameTypes.Find("SlotSelection")!.Size];
            BitConverter.GetBytes(pages[1]).CopyTo(selection, 0xa0);   // actionbarEntityIds[0]
            BitConverter.GetBytes(pages[3]).CopyTo(selection, 0xa4);   // actionbarEntityIds[1]
            _kiln.Entities.SetBytes(_ada.Entity, "SlotSelection", selection);

            var bag = _game.Bag(_ada.Entity.Value);

            Assert.Equal([pages[0], pages[2], pages[4]], bag.Select(s => new SlotId(s.Slot).Inventory.Value).Distinct());
            Assert.Equal(240, bag.Sum(s => s.Count));
        });
    }

    [Theory]
    [InlineData(MessageStyle.Popup)]
    [InlineData(MessageStyle.Chat)]
    [InlineData(MessageStyle.Both)]
    public void A_player_whose_game_has_no_popups_reads_a_message_once_in_the_chat(MessageStyle style)
    {
        var game = new KilnGame(null!, null, () => new SorterConfig { Messages = style });
        _kiln.Run(() => game.Tell(_ada.Entity.Value, new PlayerMessage("Rangé : Bois (125)", "popup", IsWarning: false)));
        _kiln.Step();
        Assert.Contains("Rangé : Bois (125)", Assert.Single(_ada.Chat).Text);
    }

    [Fact]
    public void A_popup_drawn_by_the_players_own_game_is_the_only_message()
    {
        var shown = new List<string>();
        var game = new KilnGame(null!, null, () => new SorterConfig(), (player, message) =>
        {
            Assert.Equal(_ada.Entity, player);
            shown.Add(message.Popup);
            return true;
        });
        _kiln.Run(() => game.Tell(_ada.Entity.Value, new PlayerMessage("chat", "popup", IsWarning: false)));
        _kiln.Step();
        Assert.Equal(["popup"], shown);
        Assert.Empty(_ada.Chat);
    }

    [Fact]
    public void Full_chests_are_told_by_default() => Assert.True(new SorterConfig().FullChests);

    [Fact]
    public void Popups_are_the_default() => Assert.Equal(MessageStyle.Popup, new SorterConfig().Messages);
}
