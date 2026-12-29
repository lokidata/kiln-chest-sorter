using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class TabsTests
{
    // The tabs are drawn in the middle of the window: its list was already counted for the tab before.
    [Fact]
    public void A_picked_tab_shows_from_the_next_frame()
    {
        var tabs = new Tabs();
        tabs.NextFrame();
        tabs.Picked = 2;
        Assert.Equal(0, tabs.Shown);
        tabs.NextFrame();
        Assert.Equal(2, tabs.Shown);
    }
}
