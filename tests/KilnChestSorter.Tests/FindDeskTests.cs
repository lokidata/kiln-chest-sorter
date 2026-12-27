using KilnChestSorter.Find;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

/// <summary>What the server answers to a player's find window.</summary>
public sealed class FindDeskTests
{
    private CategorySet _set = CategorySet.Of([("Bois", [], [1])]);
    private int _looked;
    private readonly FindDesk _desk;

    public FindDeskTests() => _desk = new FindDesk(() => _set, () =>
    {
        _looked++;
        return [4, 5];
    });

    [Fact]
    public void The_categories_are_sent_once_until_they_change()
    {
        var first = _desk.Categories(0, allowed: true);
        Assert.NotNull(first);
        Assert.Equal("Bois", first.Categories.Single().Name);
        Assert.NotEqual(0u, first.Revision);
        Assert.Null(_desk.Categories(first.Revision, allowed: true));
        _set = CategorySet.Of([("Pierre", [], [1])]);
        var second = _desk.Categories(first.Revision, allowed: true);
        Assert.Equal("Pierre", second!.Categories.Single().Name);
        Assert.NotEqual(first.Revision, second.Revision);
    }

    [Fact]
    public void A_player_without_the_right_is_told_so_and_gets_nothing()
    {
        var answer = _desk.Categories(0, allowed: false);
        Assert.False(answer!.Allowed);
        Assert.Empty(answer.Categories);
        Assert.Empty(_desk.Chests(allowed: false, TimeSpan.Zero).Chests);
        Assert.Equal(0, _looked);
    }

    // The search goes through every container of the world.
    [Fact]
    public void Chests_are_not_searched_again_for_a_few_seconds()
    {
        Assert.Equal([4u, 5u], _desk.Chests(allowed: true, TimeSpan.FromSeconds(1)).Chests);
        _desk.Chests(allowed: true, TimeSpan.FromSeconds(3));
        Assert.Equal(1, _looked);
        _desk.Chests(allowed: true, TimeSpan.FromSeconds(7));
        Assert.Equal(2, _looked);
    }
}
