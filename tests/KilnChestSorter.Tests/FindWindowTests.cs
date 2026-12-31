using Kiln.TestKit;
using KilnChestSorter.Find;

namespace KilnChestSorter.Tests;

public sealed class FindWindowTests
{
    // The game may still have another language when the window is made.
    [Fact]
    public void The_title_is_there_in_every_language_of_the_game()
    {
        using var kiln = new KilnHarness(new KilnHarnessOptions { Side = HarnessSide.JoinedClient }) { Language = "fr-fr" };
        kiln.Load<ChestSorterMod>();
        kiln.Step(5);
        using var window = kiln.Run(() => new FindWindow(_ => { }, () => { }));
        Assert.Equal("Tri des coffres", window.Title.For("fr-fr"));
        Assert.Equal("Chest sorting", window.Title.For("en-us"));
        Assert.Equal("Chest sorting", window.Title.For("nl-nl"));   // no texts of ours
    }
}
