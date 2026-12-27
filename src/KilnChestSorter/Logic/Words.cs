using System.Globalization;
using System.Text;

namespace KilnChestSorter.Logic;

/// <summary>The words of chest names and categories, compared without case, accents or ligatures.</summary>
public static class Words
{
    // A table and not string.Normalize: that call leaves accents in place when .NET runs without ICU
    // (InvariantGlobalization), and a game server under Wine may.
    private static readonly Dictionary<char, string> Plain = Table(
        ("a", "àáâãäåāăą"), ("ae", "æ"), ("c", "çćĉċč"), ("d", "ďđð"), ("e", "èéêëēĕėęě"), ("g", "ĝğġģ"), ("h", "ĥħ"),
        ("i", "ìíîïĩīĭįı"), ("j", "ĵ"), ("k", "ķ"), ("l", "ĺļľŀł"), ("n", "ñńņň"), ("o", "òóôõöøōŏő"), ("oe", "œ"),
        ("r", "ŕŗř"), ("s", "śŝşšș"), ("ss", "ß"), ("t", "ţťŧț"), ("u", "ùúûüũūŭůűų"), ("w", "ŵ"), ("y", "ýÿŷ"), ("z", "źżž"));

    /// <summary>"Épices" gives "epices", "Œufs" gives "oeufs".</summary>
    public static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            var lower = char.ToLowerInvariant(c);
            if (Plain.TryGetValue(lower, out var plain)) folded.Append(plain);
            else folded.Append(lower);
        }
        return folded.ToString();
    }

    /// <summary>A folded word without its final "s". Words of up to three letters stay as they are ("jus").</summary>
    public static string Singular(string folded) =>
        folded.Length > 3 && folded.EndsWith('s') ? folded[..^1] : folded;

    /// <summary>The folded words of a name, cut at everything that is neither a letter nor a digit.</summary>
    public static IReadOnlyList<string> Split(string? name) => [.. Written(name).Select(Fold)];

    /// <summary>The same words as they are written.</summary>
    public static IReadOnlyList<string> Written(string? name)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var c in (name ?? "") + " ")
        {
            if (char.IsLetterOrDigit(c) || (word.Length > 0 && CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark))
            {
                word.Append(c);
                continue;
            }
            if (word.Length > 0) words.Add(word.ToString());
            word.Clear();
        }
        return words;
    }

    private static Dictionary<char, string> Table(params (string Plain, string Letters)[] rows) =>
        rows.SelectMany(r => r.Letters.Select(l => (l, r.Plain))).ToDictionary(p => p.l, p => p.Plain);
}
