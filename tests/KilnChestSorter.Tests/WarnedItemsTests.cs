using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class WarnedItemsTests
{
    private readonly WarnedItems _warned = new();

    [Fact]
    public void An_item_is_fresh_once_per_player()
    {
        Assert.Equal([1u, 2u], _warned.Fresh(7, [1, 2, 1]));
        Assert.Equal([3u], _warned.Fresh(7, [1, 3]));
        Assert.Equal([1u], _warned.Fresh(8, [1]));
    }

    [Fact]
    public void A_player_who_left_is_warned_again()
    {
        _warned.Fresh(7, [1]);
        _warned.Fresh(8, [1]);
        _warned.Forget(7);
        Assert.Equal([1u], _warned.Fresh(7, [1]));
        Assert.Empty(_warned.Fresh(8, [1]));
    }
}
