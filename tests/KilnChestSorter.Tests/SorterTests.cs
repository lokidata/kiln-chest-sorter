using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class SorterTests
{
    private const uint Ada = 1, Bob = 2;
    private const uint Log = 11, Iron = 12, Key = 13;
    private const uint WoodChest = 101, Plain = 102, OreChest = 103;

    private static readonly CategorySet Set = CategorySet.Read(
        """{"categories": {"Wood": {"items": ["11"]}, "Ores": {"items": ["12"]}}}""", []);

    private readonly FakeGame _game = new();
    private readonly Sorter _sorter;
    private TimeSpan _now;
    private bool _tellFull = true;

    public SorterTests()
    {
        _sorter = new Sorter(_game, () => Set, () => MessageLanguage.English, (player, slot) => _game.Locked.Contains((player, slot)), () => _tellFull);
        _game.Chests[WoodChest] = new() { Name = "WOOD" };
        _game.Chests[Plain] = new() { Items = { [Log] = 1 } };
        _game.Chests[OreChest] = new() { Name = "Ores" };
        _game.Bags[Ada] = [new(1, Log, 125)];
        _game.Bags[Bob] = [new(2, Iron, 7)];
    }

    private void Step(double seconds = 0.02) => _sorter.Step(_now += TimeSpan.FromSeconds(seconds));

    /// <summary>What a station does: the interaction, then a third of a second later one transfer per chest in reach.</summary>
    private void UseStation(uint player, params uint[] chests)
    {
        _sorter.StationUsed(player);
        Step(0.35);
        foreach (var chest in chests) _sorter.Transferred(player, chest, _game.QuickStack(player, chest).Result);
        Step();
    }

    private void PressR(uint player, uint chest)
    {
        _sorter.Transferred(player, chest, _game.QuickStack(player, chest).Result);
        Step();
    }

    [Fact]
    public void What_is_in_a_locked_slot_stays_in_the_bag()
    {
        _game.Bags[Ada] = [new(1, Log, 125), new(2, Log, 10)];
        _game.Locked.Add((Ada, 1));
        UseStation(Ada, WoodChest);
        PressR(Ada, WoodChest);
        Assert.Equal([new BagStack(1, Log, 125)], _game.Bags[Ada]);
        Assert.Equal(10, _game.Chests[WoodChest].Items[Log]);
    }

    [Fact]
    public void An_item_in_a_locked_slot_is_not_said_to_lack_a_category()
    {
        _game.Bags[Ada] = [new(1, Key, 1)];
        _game.Locked.Add((Ada, 1));
        UseStation(Ada, WoodChest);
        Assert.Empty(_game.Told);
    }

    [Fact]
    public void A_station_prefers_the_named_chest_to_an_unnamed_one_that_holds_the_item()
    {
        UseStation(Ada, Plain, WoodChest);
        Assert.Equal(125, _game.Chests[WoodChest].Items[Log]);
        Assert.Equal(1, _game.Chests[Plain].Items[Log]);
        Assert.Empty(_game.Protected);
    }

    [Fact]
    public void A_station_uses_the_next_named_chest_when_the_first_is_full()
    {
        _game.Chests[WoodChest].Room = 25;
        _game.Chests[104] = new() { Name = "Wood 2" };
        UseStation(Ada, Plain, WoodChest, 104);
        Assert.Equal(25, _game.Chests[WoodChest].Items[Log]);
        Assert.Equal(100, _game.Chests[104].Items[Log]);
    }

    [Fact]
    public void What_the_named_chests_cannot_take_falls_back_to_the_game_quick_stack()
    {
        _game.Chests[WoodChest].Room = 25;
        UseStation(Ada, Plain, WoodChest);
        Assert.Equal(101, _game.Chests[Plain].Items[Log]);
        Assert.Empty(_game.Bag(Ada));
        Assert.Equal([(Ada, "Sorted: Wood (25), existing stacks (100)"), (Ada, "No room left: Wood (100 item11)")], _game.Told);
    }

    [Fact]
    public void R_on_a_full_named_chest_says_so()
    {
        _game.Chests[WoodChest].Room = 0;
        PressR(Ada, WoodChest);
        Assert.Equal((Ada, "No room left: Wood (125 item11)"), Assert.Single(_game.Told));
        Assert.Equal(125, _game.Bag(Ada).Single().Count);
    }

    [Fact]
    public void Several_full_chests_are_one_message()
    {
        _game.Bags[Ada] = [new(1, Log, 100), new(2, Log, 25), new(3, Iron, 7)];
        _game.Chests[WoodChest].Room = _game.Chests[OreChest].Room = 0;
        UseStation(Ada, WoodChest, OreChest);
        Assert.Equal((Ada, "No room left: Wood (125 item11), Ores (7 item12)"), Assert.Single(_game.Told));
    }

    [Fact]
    public void Nothing_is_said_when_another_chest_of_the_category_takes_the_rest()
    {
        _game.Chests[WoodChest].Room = 25;
        _game.Chests[104] = new() { Name = "Wood 2" };
        UseStation(Ada, WoodChest, 104);
        Assert.Equal((Ada, "Sorted: Wood (125)"), Assert.Single(_game.Told));
    }

    [Fact]
    public void An_item_that_stays_for_another_reason_is_not_a_full_chest()
    {
        _game.MovesAreRefused = true;
        PressR(Ada, WoodChest);
        Assert.Empty(_game.Told);
    }

    [Fact]
    public void The_server_can_turn_the_message_about_full_chests_off()
    {
        _tellFull = false;
        _game.Chests[WoodChest].Room = 0;
        PressR(Ada, WoodChest);
        Assert.Empty(_game.Told);
    }

    [Fact]
    public void A_station_without_a_named_chest_falls_back_to_the_game_quick_stack()
    {
        UseStation(Ada, Plain);
        Assert.Equal(126, _game.Chests[Plain].Items[Log]);
    }

    [Fact]
    public void R_on_a_named_chest_puts_in_items_it_did_not_hold()
    {
        PressR(Ada, WoodChest);
        Assert.Equal(125, _game.Chests[WoodChest].Items[Log]);
        Assert.Equal((Ada, "Sorted: Wood (125)"), Assert.Single(_game.Told));
    }

    [Fact]
    public void R_on_an_unnamed_chest_is_left_to_the_game()
    {
        _game.Bags[Ada] = [new(1, Log, 5), new(3, Iron, 4), new(4, Key, 1)];
        PressR(Ada, Plain);
        Assert.Equal([new BagStack(3, Iron, 4), new BagStack(4, Key, 1)], _game.Bag(Ada));
        Assert.Empty(_game.Told);
    }

    [Fact]
    public void Items_the_game_stacked_are_told_as_existing_stacks()
    {
        _game.Chests[WoodChest].Items[Key] = 1;
        _game.Bags[Ada] = [new(1, Log, 5), new(4, Key, 3)];
        PressR(Ada, WoodChest);
        Assert.Equal((Ada, "Sorted: Wood (5), existing stacks (3)"), Assert.Single(_game.Told));
    }

    [Fact]
    public void An_item_without_a_category_left_by_a_station_is_told_and_logged_once()
    {
        _game.Bags[Ada] = [new(4, Key, 1)];
        UseStation(Ada, WoodChest);
        UseStation(Ada, WoodChest);
        Assert.Equal((Ada, "No category, left in your bag: item13"), Assert.Single(_game.Told));
        Assert.Single(_game.Logged, l => l.Contains("item13"));
    }

    [Fact]
    public void An_item_without_a_category_is_told_again_in_a_new_session()
    {
        _game.Bags[Ada] = [new(4, Key, 1)];
        UseStation(Ada, WoodChest);
        _sorter.PlayerLeft(Ada);
        UseStation(Ada, WoodChest);
        Assert.Equal(2, _game.Told.Count);
    }

    [Fact]
    public void R_never_warns_about_items_without_a_category()
    {
        _game.Bags[Ada] = [new(4, Key, 1)];
        PressR(Ada, WoodChest);
        Assert.Empty(_game.Told);
    }

    [Fact]
    public void The_protection_lasts_until_the_station_puts_things_away()
    {
        _sorter.StationUsed(Ada);
        Step(0.35);
        Assert.Contains((Ada, Log), _game.Protected);
    }

    [Fact]
    public void The_protection_ends_after_three_seconds_when_no_transfer_follows()
    {
        _sorter.StationUsed(Ada);
        Step(1);
        Assert.NotEmpty(_game.Protected);
        Step(3);
        Assert.Empty(_game.Protected);
    }

    [Fact]
    public void The_protection_ends_when_the_player_leaves()
    {
        _sorter.StationUsed(Ada);
        _sorter.PlayerLeft(Ada);
        Assert.Empty(_game.Protected);
    }

    [Fact]
    public void Using_the_station_twice_in_a_row_protects_once()
    {
        _sorter.StationUsed(Ada);
        UseStation(Ada, WoodChest);
        Assert.Empty(_game.Protected);
        Assert.Equal(125, _game.Chests[WoodChest].Items[Log]);
    }

    [Fact]
    public void Two_players_are_sorted_and_told_separately()
    {
        _sorter.StationUsed(Ada);
        _sorter.StationUsed(Bob);
        Step(0.35);
        foreach (var chest in new[] { WoodChest, OreChest })
        {
            _sorter.Transferred(Ada, chest, 0);
            _sorter.Transferred(Bob, chest, 0);
        }
        Step();
        Assert.Equal([(Ada, "Sorted: Wood (125)"), (Bob, "Sorted: Ores (7)")], _game.Told);
        Assert.Empty(_game.Protected);
    }

    [Fact]
    public void A_transfer_during_a_sort_waits_for_its_end()
    {
        _game.Gate = new TaskCompletionSource();
        PressR(Ada, WoodChest);
        _game.Bags[Ada].Add(new(5, Iron, 3));
        PressR(Ada, OreChest);
        Assert.Empty(_game.Told);
        _game.Gate.SetResult();
        Step();
        Assert.Equal(["Sorted: Wood (125)", "Sorted: Ores (3)"], _game.Told.Select(t => t.Text));
    }

    [Fact]
    public void Without_protection_the_station_still_sorts_what_the_game_left()
    {
        _game.ProtectionFails = true;
        _game.Bags[Ada] = [new(1, Log, 5), new(3, Iron, 4)];
        UseStation(Ada, Plain, OreChest);
        Assert.Equal(4, _game.Chests[OreChest].Items[Iron]);
    }

    [Fact]
    public void A_failing_move_is_logged_and_ends_the_protection()
    {
        _game.MovesThrow = true;
        UseStation(Ada, WoodChest);
        Assert.Contains(_game.Logged, l => l.Contains("broken"));
        Assert.Empty(_game.Protected);
        _game.MovesThrow = false;
        UseStation(Ada, WoodChest);
        Assert.Equal(125, _game.Chests[WoodChest].Items[Log]);
    }

    [Fact]
    public void Every_sort_leaves_one_line_in_the_log()
    {
        UseStation(Ada, Plain, WoodChest);
        PressR(Bob, Plain);
        Assert.Equal(["player 1, station, 2 chests, 1 named: Wood 125, stacked 0", "player 2, quick stack, 1 chests, 0 named: stacked 0"],
            _game.Logged);
    }

    [Fact]
    public void Stop_ends_every_protection()
    {
        _sorter.StationUsed(Ada);
        _sorter.StationUsed(Bob);
        _sorter.Stop();
        Assert.Empty(_game.Protected);
    }

    [Theory]
    [InlineData("Prop_Storage_Loot_Drop_Station_16x16", true)]
    [InlineData("Prop_Storage_Loot_Drop_Station_24x24", true)]
    [InlineData("Prop_Decoration_T1_Storage_24_Magic", false)]
    [InlineData(null, false)]
    public void The_quick_stack_stations_are_known_by_their_template(string? template, bool expected) =>
        Assert.Equal(expected, Sorter.IsQuickStackStation(template));
}
