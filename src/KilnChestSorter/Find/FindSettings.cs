using Kiln;

namespace KilnChestSorter.Find;

/// <summary>The colours of a chest that is shown.</summary>
public enum GlowColour
{
    /// <summary>The colour of Kiln's own outlines.</summary>
    Gold,
    /// <summary>Green.</summary>
    Green,
    /// <summary>Blue.</summary>
    Blue,
    /// <summary>Red.</summary>
    Red,
    /// <summary>White.</summary>
    White,
}

/// <summary>How chests are shown to a player (<c>kiln/config/kiln-chest-sorter-find-client.json</c> in their game).</summary>
public sealed class FindSettings
{
    [Comment("How long the chests are shown, in seconds.")]
    [Personal("only changes what you see"), Range(3, 120)]
    public int Seconds { get; set; } = 15;

    [Comment("The chests glow.")]
    [Personal("only changes what you see")]
    public bool Glow { get; set; } = true;

    [Comment("The name and the distance of a chest are above it.")]
    [Personal("only changes what you see")]
    public bool Label { get; set; } = true;

    [Comment("The size of the labels in percent.")]
    [Personal("only changes what you see"), Range(50, 300)]
    public int LabelSize { get; set; } = 100;

    [Comment("The glow is seen through walls. Labels always are.")]
    [Personal("only changes what you see")]
    public bool ThroughWalls { get; set; } = true;

    [Comment("The colour: Gold, Green, Blue, Red or White.")]
    [Personal("only changes what you see")]
    public GlowColour Colour { get; set; } = GlowColour.Gold;

    [Comment("How far chests are looked for, in metres. The game only knows the ones it has loaded around you.")]
    [Personal("only changes what you see"), Range(5, 200)]
    public int Metres { get; set; } = 50;
}
