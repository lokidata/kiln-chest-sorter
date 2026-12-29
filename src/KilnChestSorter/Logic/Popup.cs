using System.Globalization;
using System.Text;

namespace KilnChestSorter.Logic;

/// <summary>Lays out the text of a popup: Kiln shows four lines of 512 bytes in all, and breaks none itself. The first
/// is its title, in bold: a list that does not fit there goes under it.</summary>
public static class Popup
{
    private const int MaxLines = 4, MaxBytes = 512;
    private const int Columns = 60;

    /// <summary>A text with a list in it, with as many entries as fit and the number of the others.</summary>
    /// <param name="template">The text, with {0} for the list.</param>
    /// <param name="entries">The list.</param>
    /// <param name="left">How many entries were left out before.</param>
    public static string Layout(string template, IReadOnlyList<string> entries, int left = 0)
    {
        for (var shown = entries.Count; ; shown--)
        {
            var list = Join(entries.Take(shown), left + entries.Count - shown);
            var lines = Wrap(template.Replace("{0}", list));
            if (lines.Count > 1 && template.EndsWith("{0}", StringComparison.Ordinal) && template[..^3].Trim() is { Length: > 0 } title) lines = [title, .. Wrap(list)];
            if (Fits(lines)) return string.Join('\n', lines);
            if (shown > 1) continue;
            while (!Fits(lines)) lines.RemoveAt(lines.Count - 1);   // one name fills the popup
            return string.Join('\n', lines);
        }
    }

    /// <summary>The entries of a list and how many are missing: "a, b… (+3)".</summary>
    public static string Join(IEnumerable<string> entries, int left) => string.Join(", ", entries) + (left > 0 ? $"… (+{left})" : "");

    private static bool Fits(List<string> lines) => lines.Count <= MaxLines && Encoding.UTF8.GetByteCount(string.Join('\n', lines)) <= MaxBytes;

    private static List<string> Wrap(string text)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).SelectMany(Pieces))
        {
            if (line.Length > 0 && Width(line) + 1 + Width(word) > Columns)
            {
                lines.Add(line);
                line = "";
            }
            line = line.Length == 0 ? word : $"{line} {word}";
        }
        lines.Add(line);
        return lines;
    }

    // A word wider than a line is cut: some languages write without spaces.
    private static IEnumerable<string> Pieces(string word)
    {
        var piece = new StringBuilder();
        var width = 0;
        foreach (var letter in Letters(word))
        {
            if (width + Width(letter) > Columns)
            {
                yield return piece.ToString();
                piece.Clear();
                width = 0;
            }
            piece.Append(letter);
            width += Width(letter);
        }
        yield return piece.ToString();
    }

    private static IEnumerable<string> Letters(string text)
    {
        for (var letters = StringInfo.GetTextElementEnumerator(text); letters.MoveNext();) yield return letters.GetTextElement();
    }

    // Chinese, Japanese and Korean letters are twice as wide.
    private static int Width(string text) => Letters(text).Sum(l => l[0] is (>= '\u1100' and <= '\u115f') or (>= '\u2e80' and <= '\ud7a3') or (>= '\uf900' and <= '\ufaff') or (>= '\uff00' and <= '\uff60') ? 2 : 1);
}
