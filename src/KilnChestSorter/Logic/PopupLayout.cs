namespace KilnChestSorter.Logic;

/// <summary>Where a player wants the popups.</summary>
public enum PopupCorner
{
    /// <summary>Kiln's own place, drawn by Kiln.</summary>
    Default,

    /// <summary>The top left corner.</summary>
    TopLeft,

    /// <summary>The top right corner.</summary>
    TopRight,

    /// <summary>The bottom left corner.</summary>
    BottomLeft,

    /// <summary>The bottom right corner.</summary>
    BottomRight,
}

/// <summary>A player's place for the popups.</summary>
/// <param name="Corner">The corner.</param>
/// <param name="OffsetX">The distance from the corner's side, in percent of the screen's width.</param>
/// <param name="OffsetY">The distance from the corner's top or bottom, in percent of the screen's height.</param>
/// <param name="Size">The size in percent.</param>
public readonly record struct Placement(PopupCorner Corner, float OffsetX, float OffsetY, int Size)
{
    /// <summary>True when the player picked a corner, so the mod draws the popups instead of Kiln.</summary>
    public bool IsOwn => Corner != PopupCorner.Default;
}

/// <summary>A popup on the screen, in pixels.</summary>
/// <param name="X">The left edge.</param>
/// <param name="Y">The top edge.</param>
/// <param name="Width">The width.</param>
/// <param name="Height">The height.</param>
/// <param name="Scale">The size it is drawn at, 1 for Kiln's own.</param>
public readonly record struct PopupBox(float X, float Y, float Width, float Height, float Scale);

/// <summary>Places the popups the mod draws itself.</summary>
public static class PopupLayout
{
    private const float Gap = 8, Edge = 20;

    /// <summary>The boxes of the popups, the newest at the corner; one without room, and every older one, is left out.</summary>
    /// <param name="place">The player's place.</param>
    /// <param name="screenWidth">The width of the screen.</param>
    /// <param name="screenHeight">The height of the screen.</param>
    /// <param name="scale">The scale of the display.</param>
    /// <param name="popups">The sizes of the popups at 100 percent, the newest first.</param>
    public static List<PopupBox> Layout(Placement place, float screenWidth, float screenHeight, float scale, IReadOnlyList<(float Width, float Height)> popups)
    {
        var right = place.Corner is PopupCorner.TopRight or PopupCorner.BottomRight;
        var bottom = place.Corner is PopupCorner.BottomLeft or PopupCorner.BottomRight or PopupCorner.Default;
        var size = Math.Clamp(place.Size, 50, 200) / 100f;
        var fromSide = Edge * scale + Percent(place.OffsetX) * screenWidth;
        var fromEnd = Edge * scale + Percent(place.OffsetY) * screenHeight;   // grows with every popup

        var boxes = new List<PopupBox>();
        foreach (var popup in popups)
        {
            var (width, height) = popup;
            var fit = Math.Min(size, Math.Min(screenWidth / width, screenHeight / height));
            (width, height) = (width * fit, height * fit);
            var x = Math.Clamp(right ? screenWidth - fromSide - width : fromSide, 0, Math.Max(0, screenWidth - width));
            var y = bottom ? screenHeight - fromEnd - height : fromEnd;
            if (boxes.Count == 0) y = Math.Clamp(y, 0, Math.Max(0, screenHeight - height));
            else if (y < 0 || y + height > screenHeight) break;
            boxes.Add(new PopupBox(x, y, width, height, fit));
            fromEnd = (bottom ? screenHeight - y : y + height) + Gap * scale * size;
        }
        return boxes;
    }

    private static float Percent(float value) => float.IsFinite(value) ? Math.Clamp(value, 0, 50) / 100 : 0;
}
