namespace KilnChestSorter.Logic;

/// <summary>The tab of a window that is drawn every frame: one frame shows one tab, from its first line to its last.</summary>
public sealed class Tabs
{
    /// <summary>The tab the player picked last. A field, for the widget that changes it.</summary>
    public int Picked;

    /// <summary>The tab this frame shows.</summary>
    public int Shown { get; private set; }

    /// <summary>Call it before a frame is drawn.</summary>
    public void NextFrame() => Shown = Picked;
}
