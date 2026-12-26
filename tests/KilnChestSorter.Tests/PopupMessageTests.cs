using Kiln;
using KilnChestSorter.Popups;

namespace KilnChestSorter.Tests;

public sealed class PopupMessageTests
{
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 0)]
    [InlineData(false, 3)]   // the transport may add zeros
    public void A_message_arrives_as_it_was_sent(bool warning, int padding)
    {
        var sent = new PopupMessage("Rangé : Bois (4),\nMinerais (2)", warning);
        var writer = new NetWriter();
        sent.Encode(writer);
        var reader = new NetReader([.. writer.ToArray(), .. new byte[padding]]);
        Assert.Equal(sent, PopupMessage.Decode(ref reader));
    }

    [Fact]
    public void The_settings_of_a_player_leave_the_place_to_the_server_until_they_pick_a_corner()
    {
        Assert.Equal(new Logic.Placement(Logic.PopupCorner.Default, 0, 0, 100), new PopupSettings().Placement);
        Assert.False(new PopupSettings().Placement.IsOwn);
        Assert.True(new PopupSettings { Corner = Logic.PopupCorner.TopLeft }.Placement.IsOwn);
    }
}
