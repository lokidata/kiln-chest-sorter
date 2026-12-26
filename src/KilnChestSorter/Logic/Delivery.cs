namespace KilnChestSorter.Logic;

/// <summary>Where players read the messages.</summary>
public enum MessageStyle
{
    /// <summary>A popup; the chat for a player whose game shows none.</summary>
    Popup,

    /// <summary>The chat.</summary>
    Chat,

    /// <summary>A popup and the chat.</summary>
    Both,
}

/// <summary>Decides where a message goes.</summary>
public static class Delivery
{
    /// <summary>Sends a message as the setting says, and to the chat when the popup did not show.</summary>
    /// <param name="style">The setting.</param>
    /// <param name="popup">Shows the popup; false when the player does not get it.</param>
    /// <param name="chat">Writes the message to the chat.</param>
    public static void Send(MessageStyle style, Func<bool> popup, Action chat)
    {
        var shown = style != MessageStyle.Chat && popup();
        if (style != MessageStyle.Popup || !shown) chat();
    }
}
