using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class PopupQueueTests
{
    private readonly PopupQueue _queue = new();
    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void A_message_stays_as_long_as_the_player_wants_and_the_newest_comes_first()
    {
        _queue.Add("sorted", false, At(0), seconds: 6);
        _queue.Add("no category", true, At(1), seconds: 3);
        Assert.Equal(["no category", "sorted"], _queue.Visible(At(3.9)).Select(p => p.Text));
        Assert.Equal(["sorted"], _queue.Visible(At(4)).Select(p => p.Text));
        Assert.Empty(_queue.Visible(At(6)));
    }

    [Fact]
    public void Six_popups_show_at_most()
    {
        for (var i = 0; i < 8; i++) _queue.Add($"{i}", false, At(0), 6);
        Assert.Equal(["7", "6", "5", "4", "3", "2"], _queue.Visible(At(1)).Select(p => p.Text));
    }

    [Fact]
    public void A_popup_fades_in_and_out()
    {
        _queue.Add("a", false, At(0), 6);
        Assert.Equal(0.5, Assert.Single(_queue.Visible(At(0.1))).Opacity, 3);
        Assert.Equal(1, Assert.Single(_queue.Visible(At(3))).Opacity, 3);
        Assert.Equal(0.5, Assert.Single(_queue.Visible(At(5.75))).Opacity, 3);
    }

    [Fact]
    public void A_new_sample_replaces_the_last_one()
    {
        _queue.Add("real", false, At(0), 6);
        _queue.Sample("sample", At(1), 3);
        _queue.Sample("sample", At(2), 3);
        Assert.Equal(["sample", "real"], _queue.Visible(At(3)).Select(p => p.Text));
        Assert.Equal(["real"], _queue.Visible(At(5)).Select(p => p.Text));
    }
}
