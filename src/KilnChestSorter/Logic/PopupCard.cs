using System.Globalization;

namespace KilnChestSorter.Logic;

/// <summary>A popup in the look of Kiln's own: an icon, a caption, a bold title and a smaller body. All sizes are the game's
/// UI units, taken from Kiln (native/services/ui/window_skin.h).</summary>
/// <param name="Title">The lines of the title.</param>
/// <param name="Body">The lines under it.</param>
/// <param name="TextScale">The size of the letters the player chose in Kiln.</param>
public sealed record PopupCard(IReadOnlyList<string> Title, IReadOnlyList<string> Body, float TextScale)
{
    /// <summary>The size of the letters.</summary>
    public const float CaptionSize = 13, TitleSize = 24, BodySize = 18;

    /// <summary>The coloured edge at the left, the icon in its place, and the left of the texts.</summary>
    public const float EdgeWidth = 3, IconX = 20, IconY = 18, IconSize = 27, TextX = 61;

    /// <summary>The diamond at the top right: how far its middle is from the corner, and half its width.</summary>
    public const float SparkX = 14, SparkY = 15, SparkRadius = 2.83f;

    private const float CardWidth = 470, Padding = 15, TextRight = 25, Gap = 3, Line = 1.26f;

    /// <summary>The width of the card.</summary>
    public float Width => CardWidth;

    /// <summary>The height of the card.</summary>
    public float Height => BodyY + Body.Count * LineHeight(BodySize) + Padding + 1;

    /// <summary>The top of the caption.</summary>
    public float CaptionY => 1 + Padding;

    /// <summary>The top of the title.</summary>
    public float TitleY => CaptionY + LineHeight(CaptionSize) + Gap;

    /// <summary>The top of the body.</summary>
    public float BodyY => TitleY + Title.Count * LineHeight(TitleSize) + Gap;

    /// <summary>The height of a line of letters of a size.</summary>
    public float LineHeight(float size) => size * Line * TextScale;

    /// <summary>Lays out a text: its first line is the title, the others the body.</summary>
    /// <param name="text">The text.</param>
    /// <param name="textScale">The size of the letters the player chose in Kiln.</param>
    /// <param name="titleWidth">The width of a text in the title.</param>
    /// <param name="bodyWidth">The width of a text in the body.</param>
    public static PopupCard Of(string text, float textScale, Func<string, float> titleWidth, Func<string, float> bodyWidth)
    {
        var lines = text.Split('\n', 2);
        return new PopupCard(Wrap(lines[0], titleWidth), lines.Length > 1 ? Wrap(lines[1], bodyWidth) : [], textScale > 0 ? textScale : 1);
    }

    private static List<string> Wrap(string text, Func<string, float> width)
    {
        bool Fits(string line) => width(line) <= CardWidth - TextX - TextRight;
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (Fits(longer))
            {
                line = longer;
                continue;
            }
            if (line.Length > 0) lines.Add(line);
            line = "";
            for (var letters = StringInfo.GetTextElementEnumerator(word); letters.MoveNext();)   // only a word wider than the card is cut
            {
                if (line.Length > 0 && !Fits(line + letters.GetTextElement()))
                {
                    lines.Add(line);
                    line = "";
                }
                line += letters.GetTextElement();
            }
        }
        lines.Add(line);
        return lines;
    }
}
