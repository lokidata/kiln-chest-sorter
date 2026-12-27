using Kiln;
using Kiln.TestKit;
using KilnChestSorter.Find;

namespace KilnChestSorter.Tests;

/// <summary>The chests around the player, as their own game knows them.</summary>
public sealed class FindTests
{
    private static readonly EntityId Near = new(4100), Unplaced = new(4300);

    [Fact]
    public void The_key_that_finds_things_can_be_changed_in_kilns_menu()
    {
        using var kiln = Client();
        var key = KeyBindings.Find("kiln-chest-sorter.find");
        Assert.NotNull(key);
        Assert.Equal(KeyChord.Parse("F10"), key.Default);
    }

    [Fact]
    public void A_server_has_no_such_key()
    {
        using var kiln = new KilnHarness();
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        Assert.Null(KeyBindings.Find("kiln-chest-sorter.find"));
    }

    [Fact]
    public void Each_player_sets_how_chests_are_shown()
    {
        using var kiln = Client();
        var settings = Assert.Single(Config.All, c => c.Id.EndsWith("-find-client", StringComparison.Ordinal));
        Assert.Equal(["seconds", "glow", "label", "throughWalls", "colour", "metres"], settings.Entries.Select(e => e.Path));
        var defaults = new FindSettings();
        Assert.Equal((15, true, true, true, GlowColour.Gold, 50),
            (defaults.Seconds, defaults.Glow, defaults.Label, defaults.ThroughWalls, defaults.Colour, defaults.Metres));
    }

    [Fact]
    public void Chests_have_their_name_content_and_distance()
    {
        using var kiln = Client();
        kiln.ClientItems.SetInventory(Near, InventoryKinds.Containers, (0, new ItemId(7), 30), (2, new ItemId(9), 1));
        kiln.ClientItems.SetName(Near, "Bois");
        kiln.ClientItems.SetPosition(Near, new WorldPosition(103, 0, 4));
        kiln.ClientItems.SetInventory(Unplaced);
        var chests = kiln.Run(() => ClientChests.Around(new WorldPosition(100, 0, 0)));
        var chest = Assert.Single(chests);
        Assert.Equal((Near.Value, "Bois", 5.0), (chest.Id, chest.Name, chest.Distance));
        Assert.Equal([7u, 9u], chest.Items.Order());
    }

    [Fact]
    public void A_chest_glows_in_the_players_colour_for_the_players_time()
    {
        using var kiln = Client();
        var signs = new ChestSigns(() => new FindSettings { Colour = GlowColour.Blue, Label = false, ThroughWalls = false }, _ => { });
        var light = kiln.Run(() => signs.Light(new(Near.Value, "Bois", 5, new HashSet<uint>()), TimeSpan.FromSeconds(20)));
        kiln.Step();
        var outline = kiln.Outlines.Showing(Near);
        Assert.NotNull(outline);
        Assert.Equal(ChestSigns.ColourOf(GlowColour.Blue), outline.Color);
        kiln.Run(() => light!.Dispose());
        kiln.Step();
        Assert.Null(kiln.Outlines.Showing(Near));
    }

    [Fact]
    public void Without_glow_and_label_nothing_is_lit()
    {
        using var kiln = Client();
        var signs = new ChestSigns(() => new FindSettings { Glow = false, Label = false }, _ => { });
        Assert.Null(kiln.Run(() => signs.Light(new(Near.Value, "Bois", 5, new HashSet<uint>()), TimeSpan.FromSeconds(20))));
        kiln.Step();
        Assert.Null(kiln.Outlines.Showing(Near));
    }

    private static KilnHarness Client()
    {
        var kiln = new KilnHarness(new KilnHarnessOptions { Side = HarnessSide.JoinedClient });
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        return kiln;
    }
}
