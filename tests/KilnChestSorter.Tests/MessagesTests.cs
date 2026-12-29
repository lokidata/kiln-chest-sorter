using System.Text;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class MessagesTests
{
    [Fact]
    public void Sorted_lists_categories_and_counts_in_the_language_of_the_server()
    {
        Assert.Equal("Rangé : Minerais (12), Bois (4)", Messages.Sorted(MessageLanguage.French, [("Minerais", 12), ("Bois", 4)])?.Text);
        Assert.Equal("Sorted: Ores (12), Wood (4)", Messages.Sorted(MessageLanguage.English, [("Ores", 12), ("Wood", 4)])?.Text);
    }

    [Fact]
    public void Sorted_adds_up_the_counts_of_a_category() =>
        Assert.Equal("Sorted: Ores (15), Wood (4)",
            Messages.Sorted(MessageLanguage.English, [("Ores", 12), ("Wood", 4), ("Ores", 3)])?.Text);

    [Fact]
    public void Sorted_is_nothing_when_nothing_moved()
    {
        Assert.Null(Messages.Sorted(MessageLanguage.English, []));
        Assert.Null(Messages.Sorted(MessageLanguage.English, [("Ores", 0)]));
    }

    [Fact]
    public void Sorted_ends_with_what_the_game_stacked()
    {
        Assert.Equal("Rangé : Bois (4), piles existantes (100)", Messages.Sorted(MessageLanguage.French, [("Bois", 4)], 100)?.Text);
        Assert.Equal("Sorted: existing stacks (100)", Messages.Sorted(MessageLanguage.English, [], 100)?.Text);
    }

    [Fact]
    public void Uncategorised_names_the_items()
    {
        Assert.Equal("Sans catégorie, resté dans le sac : Clé, Carte", Messages.Uncategorised(MessageLanguage.French, ["Clé", "Carte"])?.Text);
        Assert.Equal("No category, left in your bag: Key, Map", Messages.Uncategorised(MessageLanguage.English, ["Key", "Map"])?.Text);
    }

    [Fact]
    public void Uncategorised_shows_five_names_at_most() =>
        Assert.Equal("No category, left in your bag: a, b, c, d, e… (+3)",
            Messages.Uncategorised(MessageLanguage.English, ["a", "b", "c", "d", "e", "f", "g", "h"])?.Text);

    [Fact]
    public void Uncategorised_is_nothing_without_items() => Assert.Null(Messages.Uncategorised(MessageLanguage.French, []));

    [Fact]
    public void Full_lists_what_found_no_room_by_category()
    {
        var message = Messages.Full(MessageLanguage.French, [("Bois", "bûches", 30), ("Minerais", "fer", 12), ("Bois", "bûches", 15), ("Bois", "planches", 2)])!;
        Assert.Equal("Plus de place : Bois (45 bûches, 2 planches), Minerais (12 fer)", message.Text);
        Assert.True(message.IsWarning);
        Assert.Null(Messages.Full(MessageLanguage.French, []));
    }

    [Fact]
    public void Full_names_three_items_of_a_category_at_most() =>
        Assert.Equal("No room left: Wood (1 a, 1 b, 1 c… (+2))",
            Messages.Full(MessageLanguage.English, [.. "abcde".Select(c => ("Wood", c.ToString(), 1))])!.Text);

    [Fact]
    public void Only_items_without_a_category_are_a_warning()
    {
        Assert.False(Messages.Sorted(MessageLanguage.English, [("Ores", 1)])!.IsWarning);
        Assert.True(Messages.Uncategorised(MessageLanguage.English, ["Key"])!.IsWarning);
    }

    [Fact]
    public void A_short_popup_is_the_line_of_the_chat() =>
        Assert.Equal("Rangé : Minerais (12), Bois (4)", Messages.Sorted(MessageLanguage.French, [("Minerais", 12), ("Bois", 4)])!.Popup);

    [Fact]
    public void A_long_popup_has_its_list_under_its_title()
    {
        var message = Messages.Sorted(MessageLanguage.French, [("Pierres précieuses", 12), ("Argile & Verre", 4), ("Décoration", 100), ("Minerais", 5)])!;
        Assert.Equal("Rangé :\nPierres précieuses (12), Argile & Verre (4), Décoration\n(100), Minerais (5)", message.Popup);
        Assert.DoesNotContain('\n', message.Text);
    }

    // Kiln shows the first line in bold and the others small, so an item must not go over both.
    [Theory]
    [MemberData(nameof(EveryLanguage))]
    public void The_title_of_a_long_popup_is_its_words_alone(MessageLanguage language)
    {
        var popup = Messages.Full(language, [("Blocs", "Bloc de marbre rouge", 286), ("Blocs", "Bloc de grès standard", 100), ("Blocs", "Bloc de Grès brut", 100)])!.Popup;
        var title = Texts.In(Languages.Code(language))["chat.full"].Replace("{0}", "").Trim();
        Assert.Equal([title, "Blocs (286 Bloc de marbre rouge, 100 Bloc de grès standard,", "100 Bloc de Grès brut)"], popup.Split('\n'));
    }

    public static TheoryData<MessageLanguage> EveryLanguage => [.. Enum.GetValues<MessageLanguage>()];

    [Theory]
    [MemberData(nameof(EveryLanguage))]
    public void A_popup_that_is_too_long_ends_with_how_many_are_missing(MessageLanguage language)
    {
        var message = Messages.Sorted(language, Enumerable.Range(1, 60).Select(i => ($"หมวดหมู่ 分類 {i}", 10)))!;
        var lines = message.Popup.Split('\n');
        Assert.Equal(4, lines.Length);
        Assert.True(Encoding.UTF8.GetByteCount(message.Popup) <= 512);
        var shown = message.Popup.Count(c => c == '分');
        Assert.InRange(shown, 1, 59);
        Assert.EndsWith($"… (+{60 - shown})", lines[^1]);
        Assert.Contains("分類 60 (10)", message.Text);
    }

    [Fact]
    public void A_popup_counts_the_names_the_chat_leaves_out_too()
    {
        var names = Enumerable.Range(1, 8).Select(i => new string((char)('a' + i), 50)).ToList();
        Assert.EndsWith("… (+5)", Messages.Uncategorised(MessageLanguage.English, names)!.Popup);
    }

    [Theory]
    [InlineData('x')]
    [InlineData('粘')]
    public void One_name_without_end_still_fits(char letter)
    {
        var popup = Messages.Sorted(MessageLanguage.English, [(new string(letter, 2000), 1)])!.Popup;
        Assert.InRange(popup.Split('\n').Length, 1, 4);
        Assert.InRange(Encoding.UTF8.GetByteCount(popup), 1, 512);
    }

    [Fact]
    public void A_line_break_in_a_name_does_not_add_a_line() =>
        Assert.Equal("Sorted: a b (1)", Messages.Sorted(MessageLanguage.English, [("a\nb", 1)])!.Popup);

    [Theory]
    [MemberData(nameof(EveryLanguage))]
    public void A_refused_lock_is_a_warning_that_fits(MessageLanguage language)
    {
        var message = Messages.LockRefused(language);
        Assert.True(message.IsWarning);
        Assert.InRange(message.Popup.Split('\n').Length, 1, 4);
        Assert.Equal(Texts.In(Languages.Code(language))["chat.lock_refused"], message.Text);
    }
}
