namespace KilnChestSorter.Tests;

/// <summary>What Kiln and Kilnwarden take with a fixed title: offered again when the language changes.</summary>
public sealed class InLanguageTests
{
    private readonly List<string> _log = [];
    private string _language = "fr-fr";

    private InLanguage Offer() => new(() => _language, language =>
    {
        _log.Add($"offered {language}");
        return new Leave(() => _log.Add($"withdrawn {language}"));
    });

    [Fact]
    public void It_is_offered_again_in_another_language()
    {
        using var offer = Offer();
        _language = "en-us";
        offer.Refresh();
        Assert.Equal(["offered fr-fr", "withdrawn fr-fr", "offered en-us"], _log);   // the same id cannot be there twice
    }

    [Fact]
    public void It_stays_while_the_language_does()
    {
        using var offer = Offer();
        offer.Refresh();
        Assert.Equal(["offered fr-fr"], _log);
    }

    [Fact]
    public void It_ends_once_and_does_not_come_back()
    {
        var offer = Offer();
        offer.Dispose();
        _language = "en-us";
        offer.Refresh();
        offer.Dispose();
        Assert.Equal(["offered fr-fr", "withdrawn fr-fr"], _log);
    }

    private sealed class Leave(Action leave) : IDisposable
    {
        public void Dispose() => leave();
    }
}
