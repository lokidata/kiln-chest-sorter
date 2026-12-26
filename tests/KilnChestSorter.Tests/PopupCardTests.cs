using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

/// <summary>The look of Kiln's own popups; here a bold letter is 10 wide and a small one 8. The text has 384 of the 470.</summary>
public sealed class PopupCardTests
{
    private static PopupCard Card(string text, float textScale = 1) => PopupCard.Of(text, textScale, s => s.Length * 10, s => s.Length * 8);

    [Fact]
    public void A_short_text_is_the_title()
    {
        var card = Card("Sorted: Wood (85)");
        Assert.Equal(["Sorted: Wood (85)"], card.Title);
        Assert.Empty(card.Body);
        Assert.Equal(470, card.Width);
        Assert.Equal(84.62f, card.Height, 0.01f);   // as Kiln's own with one line
    }

    [Fact]
    public void The_lines_after_the_first_are_the_body()
    {
        var card = Card("Sorted: Wood (85),\nStone (3),\nFood (2)");
        Assert.Equal(["Sorted: Wood (85),"], card.Title);
        Assert.Equal(["Stone (3), Food (2)"], card.Body);
        Assert.Equal(107.3f, card.Height, 0.01f);
    }

    [Fact]
    public void Lines_break_between_words_to_fit_the_card()
    {
        var card = Card("Sorted: " + string.Join(' ', Enumerable.Repeat("wood", 12)) + "\n" + string.Join(' ', Enumerable.Repeat("iron", 20)));
        Assert.Equal(2, card.Title.Count);
        Assert.All(card.Title, l => Assert.True(l.Length * 10 <= 384, l));
        Assert.All(card.Body, l => Assert.True(l.Length * 8 <= 384, l));
        Assert.Equal(20, string.Join(' ', card.Body).Split(' ').Length);
    }

    [Fact]
    public void A_word_wider_than_the_card_is_cut_and_nothing_is_lost()
    {
        var word = new string('収', 100);
        Assert.Equal(word, string.Concat(Card(word).Title));
        Assert.All(Card(word).Title, l => Assert.True(l.Length * 10 <= 384, l));
    }

    [Fact]
    public void Larger_letters_make_the_card_higher() => Assert.True(Card("Wood", 1.4f).Height > Card("Wood").Height);
}
