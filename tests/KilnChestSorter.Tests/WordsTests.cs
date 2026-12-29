using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class WordsTests
{
    [Theory]
    [InlineData("Décoration", "decoration")]
    [InlineData("ÉPICERIE", "epicerie")]
    [InlineData("Œufs", "oeufs")]
    [InlineData("Lætitia", "laetitia")]
    public void Fold_ignores_case_accents_and_ligatures(string text, string expected) =>
        Assert.Equal(expected, Words.Fold(text));

    [Theory]
    [InlineData("minerais", "minerai")]
    [InlineData("jus", "jus")]
    [InlineData("bloc", "bloc")]
    public void Singular_drops_a_final_s_of_words_longer_than_three_letters(string word, string expected) =>
        Assert.Equal(expected, Words.Singular(word));

    [Fact]
    public void Split_cuts_on_everything_but_letters_and_digits() =>
        Assert.Equal(["argile", "verre", "t2"], Words.Split("Argile & Verre/T2"));

    [Fact]
    public void Split_keeps_a_word_whose_accent_is_a_separate_character() =>
        Assert.Equal(["epices"], Words.Split("E\u0301pices"));

    [Fact]
    public void Written_words_are_those_of_split_as_the_player_wrote_them()
    {
        Assert.Equal(["E\u0301pices", "Œufs", "T2"], Words.Written(" E\u0301pices & Œufs/T2 \u0301"));
        Assert.Equal(["ไม้"], Words.Written("ไม้"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" *-* ")]
    public void Split_of_a_name_without_words_is_empty(string? name) => Assert.Empty(Words.Split(name));
}
