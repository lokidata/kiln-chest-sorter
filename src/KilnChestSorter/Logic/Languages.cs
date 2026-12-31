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

    /// <summary>Every language of the game, in the order of <see cref="MessageLanguage"/>. The English edition has no other.</summary>
    public static IReadOnlyList<string> All { get; } =
#if ENGLISH_ONLY
        [English];
#else
        [English, "fr-fr", "de-de", "es-es", "it-it", "ja-jp", "ko-kr", "pl-pl", "pt-br", "ru-ru", "th-th", "tr-tr", "uk-ua", "zh-cn", "zh-tw"];
#endif

    /// <summary>The code of a setting; English for a language this edition does not have.</summary>
    public static string Code(MessageLanguage language) => All.ElementAtOrDefault((int)language) ?? English;
}
