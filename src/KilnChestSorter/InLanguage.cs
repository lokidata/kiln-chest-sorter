namespace KilnChestSorter;

/// <summary>Something whose title is fixed when it is offered. In another language it is withdrawn and offered again.
/// One thread at a time.</summary>
internal sealed class InLanguage : IDisposable
{
    private readonly Func<string> _current;
    private readonly Func<string, IDisposable> _offer;
    private IDisposable? _offered;
    private string _language;

    /// <summary>Offers it.</summary>
    /// <param name="current">The language it should have now.</param>
    /// <param name="offer">Offers it in a language; what it returns withdraws it.</param>
    public InLanguage(Func<string> current, Func<string, IDisposable> offer)
    {
        (_current, _offer, _language) = (current, offer, current());
        _offered = offer(_language);
    }

    /// <summary>Offers it again when the language is another one.</summary>
    public void Refresh()
    {
        if (_offered == null || _current() is var language && language == _language) return;
        _offered.Dispose();
        _offered = _offer(_language = language);
    }

    public void Dispose()
    {
        _offered?.Dispose();
        _offered = null;
    }
}
