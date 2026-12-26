using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class DeliveryTests
{
    [Theory]
    [InlineData(MessageStyle.Popup, true, "popup")]
    [InlineData(MessageStyle.Popup, false, "popup chat")]   // refused: the chat has it
    [InlineData(MessageStyle.Both, true, "popup chat")]
    [InlineData(MessageStyle.Both, false, "popup chat")]
    [InlineData(MessageStyle.Chat, true, "chat")]
    public void A_message_goes_where_the_setting_says_and_is_never_lost(MessageStyle style, bool popupWorks, string expected)
    {
        var used = new List<string>();
        Delivery.Send(style, () => { used.Add("popup"); return popupWorks; }, () => used.Add("chat"));
        Assert.Equal(expected, string.Join(' ', used));
    }
}
