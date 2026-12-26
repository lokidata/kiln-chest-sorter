using System.Text.RegularExpressions;
using KilnChestSorter.InGame;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class TextsTests
{
    public static TheoryData<string> AllLanguages => [.. Languages.All];

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void Every_language_has_every_text_with_the_same_places_to_fill(string language)
    {
        var english = Texts.In(Languages.English);
        var texts = Texts.In(language);
        Assert.Equal(english.Keys.Order(), texts.Keys.Order());
        foreach (var (key, text) in texts)
        {
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.True(Places(english[key]).SequenceEqual(Places(text)), $"{key}: {text}");
        }
        if (language != Languages.English) Assert.NotEqual(english["page.title"], texts["page.title"]);
    }

    [Fact]
    public void Every_setting_is_a_language_of_the_game() =>
        Assert.Equal(Languages.All.Order(), Enum.GetValues<MessageLanguage>().Select(Languages.Code).Order());

    [Theory]
    [InlineData(MessageLanguage.English, "en-us")]
    [InlineData(MessageLanguage.French, "fr-fr")]
    [InlineData(MessageLanguage.BrazilianPortuguese, "pt-br")]
    [InlineData(MessageLanguage.TraditionalChinese, "zh-tw")]
    public void A_setting_has_the_code_of_its_language(MessageLanguage setting, string code) => Assert.Equal(code, Languages.Code(setting));

    [Fact]
    public void The_chat_speaks_the_language_of_the_setting()
    {
        Assert.Equal("Einsortiert: Holz (4), vorhandene Stapel (2)", Messages.Sorted(MessageLanguage.German, [("Holz", 4)], 2)!.Text);
        Assert.Equal("Sin categoría, se queda en la mochila: Pico", Messages.Uncategorised(MessageLanguage.Spanish, ["Pico"])!.Text);
    }

    // The pause menu stops a world that the player hosts offline: the page opened from there stays empty, its title does not.
    [Theory]
    [InlineData("fr-fr", true, "Tri des coffres (hors menu pause)")]
    [InlineData("fr-fr", false, "Tri des coffres")]
    public void Only_a_world_in_the_players_game_says_that_its_page_needs_the_pause_menu_closed(string language, bool hosted, string title) =>
        Assert.Equal(title, CategoryMenu.Title(language, hosted));

    // Kiln refuses a longer title, and the mod would have no page.
    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void The_title_of_the_page_fits_in_every_language(string language) =>
        Assert.InRange(CategoryMenu.Title(language, hosted: true).Length, 1, 64);

    private static IEnumerable<string> Places(string text) => Regex.Matches(text, @"\{\d\}").Select(m => m.Value).Order();
}
