using Kiln;
using Kiln.TestKit;

namespace KilnChestSorter.Tests;

/// <summary>Seen in the game (0.2.0-dev.33.46): what the mod asks when it loads can be in another language than the game's.</summary>
public sealed class OwnKeyTests : IDisposable
{
    private const string Id = "test.find";

    private readonly KilnHarness _kiln = new(new KilnHarnessOptions { Side = HarnessSide.JoinedClient }) { Language = "fr-fr" };
    private readonly OwnKey _key;

    public OwnKeyTests()
    {
        _kiln.Load<ChestSorterMod>();
        _kiln.Step(5);
        _key = _kiln.Run(() => new OwnKey("find.key", name => KeyBindings.Register(Id, "F10", null, name)));
    }

    public void Dispose()
    {
        _key.Dispose();
        _kiln.Dispose();
    }

    [Fact]
    public void Its_name_follows_the_language_of_the_game()
    {
        Assert.Equal("Chercher des objets et des coffres", KeyBindings.Find(Id)?.Description);
        _kiln.Language = "en-us";
        _kiln.Run(_key.Step);
        Assert.Equal("Find items and chests", KeyBindings.Find(Id)?.Description);
    }

    [Fact]
    public void It_is_registered_once_for_a_language()
    {
        var key = KeyBindings.Find(Id);
        _kiln.Run(_key.Step);
        Assert.Same(key, KeyBindings.Find(Id));
    }

    [Fact]
    public void It_is_gone_with_the_mod()
    {
        _key.Dispose();
        Assert.Null(KeyBindings.Find(Id));
    }
}
