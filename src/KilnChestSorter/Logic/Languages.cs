namespace KilnChestSorter.Logic;

/// <summary>The language of the messages to players: every language of the game.</summary>
public enum MessageLanguage
{
    English,
    French,
    German,
    Spanish,
    Italian,
    Japanese,
    Korean,
    Polish,
    BrazilianPortuguese,
    Russian,
    Thai,
    Turkish,
    Ukrainian,
    SimplifiedChinese,
    TraditionalChinese,
}

/// <summary>The languages of the game, by their codes.</summary>
public static class Languages
{
    /// <summary>The language of a missing text or name.</summary>
    public const string English = "en-us";

    /// <summary>Every language of the game, in the order of <see cref="MessageLanguage"/>.</summary>
    public static IReadOnlyList<string> All { get; } =
        [English, "fr-fr", "de-de", "es-es", "it-it", "ja-jp", "ko-kr", "pl-pl", "pt-br", "ru-ru", "th-th", "tr-tr", "uk-ua", "zh-cn", "zh-tw"];

    /// <summary>The code of a setting.</summary>
    public static string Code(MessageLanguage language) => All[(int)language];
}
