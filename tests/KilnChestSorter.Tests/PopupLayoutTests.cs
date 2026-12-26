using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

/// <summary>On a screen of 1000 x 500 with popups of 128 x 52, 20 from the edges.</summary>
public sealed class PopupLayoutTests
{
    private static List<PopupBox> Layout(PopupCorner corner, float x = 0, float y = 0, int size = 100, int popups = 1, float scale = 1) =>
        PopupLayout.Layout(new Placement(corner, x, y, size), 1000, 500, scale, [.. Enumerable.Repeat((128f * scale, 52f * scale), popups)]);

    [Theory]
    [InlineData(PopupCorner.TopLeft, 20, 20)]
    [InlineData(PopupCorner.TopRight, 852, 20)]
    [InlineData(PopupCorner.BottomLeft, 20, 428)]
    [InlineData(PopupCorner.BottomRight, 852, 428)]
    public void A_popup_sits_in_its_corner(PopupCorner corner, float x, float y) =>
        Assert.Equal(new PopupBox(x, y, 128, 52, 1), Assert.Single(Layout(corner)));

    [Theory]
    [InlineData(PopupCorner.TopLeft, 120, 70)]
    [InlineData(PopupCorner.BottomRight, 752, 378)]
    public void An_offset_moves_it_away_from_its_corner_in_percent_of_the_screen(PopupCorner corner, float x, float y)
    {
        var box = Assert.Single(Layout(corner, 10, 10));
        Assert.Equal((x, y), (box.X, box.Y));
    }

    [Theory]
    [InlineData(50, 64, 26)]
    [InlineData(200, 256, 104)]
    public void The_size_changes_the_whole_box(int size, float width, float height)
    {
        var box = Assert.Single(Layout(PopupCorner.TopLeft, size: size));
        Assert.Equal((width, height, size / 100f), (box.Width, box.Height, box.Scale));
    }

    [Fact]
    public void The_scale_of_the_display_counts()
    {
        var box = Assert.Single(Layout(PopupCorner.TopLeft, scale: 2));
        Assert.Equal((40f, 256f, 104f), (box.X, box.Width, box.Height));
    }

    [Fact]
    public void Older_popups_stack_away_from_the_edge()
    {
        Assert.Equal([20f, 80f, 140f], Layout(PopupCorner.TopLeft, popups: 3).Select(b => b.Y));
        Assert.Equal([428f, 368f, 308f], Layout(PopupCorner.BottomLeft, popups: 3).Select(b => b.Y));
    }

    [Fact]
    public void Popups_without_room_are_left_out() => Assert.Equal(8, Layout(PopupCorner.TopLeft, popups: 20).Count);

    [Theory]
    [InlineData(500, 500, 999)]
    [InlineData(-5, float.NaN, -1)]
    public void Values_out_of_range_never_leave_the_screen(float x, float y, int size)
    {
        foreach (var corner in Enum.GetValues<PopupCorner>())
            Assert.All(Layout(corner, x, y, size), b => Assert.True(b.X >= 0 && b.Y >= 0 && b.X + b.Width <= 1000 && b.Y + b.Height <= 500, b.ToString()));
    }

    [Fact]
    public void A_popup_wider_than_the_screen_shrinks()
    {
        var box = Assert.Single(PopupLayout.Layout(new Placement(PopupCorner.TopLeft, 0, 0, 200), 1000, 500, 1, [(2028, 52)]));
        Assert.Equal((0f, 1000f), (box.X, box.Width), new Near());
    }

    private sealed class Near : IEqualityComparer<(float, float)>
    {
        public bool Equals((float, float) a, (float, float) b) => Math.Abs(a.Item1 - b.Item1) < 0.01 && Math.Abs(a.Item2 - b.Item2) < 0.01;
        public int GetHashCode((float, float) a) => 0;
    }
}
