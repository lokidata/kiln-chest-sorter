using Kiln;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Popups;

/// <summary>A player's own settings (<c>kiln/config/kiln-chest-sorter-popup.json</c> in their game).</summary>
public sealed class PopupSettings
{
    internal const int DefaultSeconds = 6;

    [Comment("Where the popups show: Default (where Kiln shows its own, at the left with the game's look), TopLeft, TopRight, BottomLeft or BottomRight.")]
    [Personal("only changes what you see", ServerReads = true)]
    public PopupCorner Corner { get; set; } = PopupCorner.Default;

    [Comment("How far the popups are from their corner's side, in percent of the screen's width. Needs a corner.")]
    [Personal("only changes what you see"), Range(0, 50)]
    public float OffsetX { get; set; }

    [Comment("How far the popups are from their corner's top or bottom, in percent of the screen's height. Needs a corner.")]
    [Personal("only changes what you see"), Range(0, 50)]
    public float OffsetY { get; set; }

    [Comment("The size of the popups in percent. Needs a corner.")]
    [Personal("only changes what you see"), Range(50, 200)]
    public int Size { get; set; } = 100;

    [Comment("How long a popup stays, in seconds.")]
    [Personal("only changes what you see", ServerReads = true), Range(1, 30)]
    public int Seconds { get; set; } = DefaultSeconds;

    internal Placement Placement => new(Corner, OffsetX, OffsetY, Size);
}
