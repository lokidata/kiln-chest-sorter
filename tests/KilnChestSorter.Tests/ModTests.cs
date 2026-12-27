using Kiln;
using Kiln.TestKit;

namespace KilnChestSorter.Tests;

/// <summary>The test kit has no container names, moves or transfers: what the mod does with them is tested in a server, InServerTests.</summary>
public sealed class ModTests
{
    [Fact]
    public void A_server_that_lacks_a_feature_is_told_why_nothing_is_sorted()
    {
        using var kiln = new KilnHarness();
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        Assert.True(kiln.HasLog("inactive: this Kiln or game version lacks"));
        Assert.True(kiln.HasLog("items.move"));
    }

    [Theory]
    [InlineData(HarnessSide.DedicatedServer)]   // the server reads the corner of each player, so it has the settings too
    [InlineData(HarnessSide.JoinedClient)]
    public void The_popup_settings_are_there_on_both_sides(HarnessSide side)
    {
        using var kiln = new KilnHarness(new KilnHarnessOptions { Side = side });
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        var settings = Assert.Single(Config.All, c => c.Id.EndsWith("-popup", StringComparison.Ordinal));
        Assert.Equal(["corner", "offsetX", "offsetY", "size", "seconds"], settings.Entries.Select(e => e.Path));
        Assert.Equal(["corner", "seconds"], settings.Entries.Where(e => e.ServerReads).Select(e => e.Path));
    }

    // Kiln's page Keys lists the bindings. The game still gets the key: its own text fields do not say that somebody types.
    [Fact]
    public void The_key_that_locks_a_slot_can_be_changed_in_kilns_menu()
    {
        using var kiln = new KilnHarness(new KilnHarnessOptions { Side = HarnessSide.JoinedClient });
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        var key = KeyBindings.Find("kiln-chest-sorter.lock-slot");
        Assert.NotNull(key);
        Assert.Equal(KeyChord.Parse("L"), key.Default);
        Assert.True(key.OnGameScreens);
        Assert.False(key.Consume);
    }

    [Fact]
    public void A_server_has_no_key()
    {
        using var kiln = new KilnHarness();
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        Assert.Null(KeyBindings.Find("kiln-chest-sorter.lock-slot"));
    }

    [Fact]
    public void The_only_place_to_set_is_the_players_own()
    {
        using var kiln = new KilnHarness();
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        var settings = Assert.Single(Config.All, c => c.Id == "kiln-chest-sorter");
        Assert.Equal(["language", "downloadItemNames", "messages", "fullChests"], settings.Entries.Select(e => e.Path));
    }

    // A player's log has to tell why a popup is not on the screen.
    [Fact]
    public void The_log_says_whether_the_game_can_draw_popups()
    {
        using var kiln = new KilnHarness(new KilnHarnessOptions { Side = HarnessSide.JoinedClient });
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        Assert.True(kiln.HasLog("popups: corner Default,"), kiln.DumpLogs());
    }

    [Fact]
    public void The_log_follows_the_settings_of_the_popups()
    {
        using var kiln = new KilnHarness(new KilnHarnessOptions { Side = HarnessSide.JoinedClient });
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        var settings = Assert.Single(Config.All, c => c.Id.EndsWith("-popup", StringComparison.Ordinal));
        var error = "";
        Assert.True(kiln.Run(() => settings.TrySet("corner", "TopRight", out error)), error);
        Assert.True(kiln.HasLog("popups: corner TopRight, no overlay here"), kiln.DumpLogs());
    }
}
