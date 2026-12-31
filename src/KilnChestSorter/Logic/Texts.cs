using System.Text.Json;

namespace KilnChestSorter.Logic;

/// <summary>The mod's texts: a file per language in <c>Texts/</c>, with the same keys in each.</summary>
public static class Texts
{
    private static readonly Lazy<Dictionary<string, IReadOnlyDictionary<string, string>>> Files = new(() => Languages.All.ToDictionary(l => l, Read));

    /// <summary>The texts of a language by key; the English ones for a language the game does not have.</summary>
    public static IReadOnlyDictionary<string, string> In(string language) => Files.Value.GetValueOrDefault(language) ?? Files.Value[Languages.English];

    /// <summary>A text in all languages, by language.</summary>
    public static IReadOnlyDictionary<string, string> Every(string key) => Languages.All.ToDictionary(l => l, l => In(l)[key]);

    private static IReadOnlyDictionary<string, string> Read(string language)
    {
        using var stream = typeof(Texts).Assembly.GetManifestResourceStream($"texts/{language}.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }
}
