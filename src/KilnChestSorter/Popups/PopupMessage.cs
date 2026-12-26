using Kiln;

namespace KilnChestSorter.Popups;

/// <summary>From the server to a player's game: a popup to draw.</summary>
/// <param name="Text">Its lines.</param>
/// <param name="IsWarning">True for a warning.</param>
public sealed record PopupMessage(string Text, bool IsWarning) : INetMessage<PopupMessage>
{
    /// <inheritdoc/>
    public void Encode(NetWriter w) => w.Bool(IsWarning).String(Text);

    /// <inheritdoc/>
    public static PopupMessage Decode(ref NetReader r)
    {
        var isWarning = r.Bool();
        return new(r.String(Notices.MaxTextBytes), isWarning);
    }
}
