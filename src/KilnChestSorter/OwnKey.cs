using Kiln;
using KilnChestSorter.Logic;
using Texts = KilnChestSorter.Logic.Texts;

namespace KilnChestSorter;

/// <summary>A key of the mod in a player's game. Kiln takes its name once, and the game may still have the language of the
/// computer when it loads the mods: in another language the key is registered again. The player's choice of key stays, Kiln
/// keeps it by the id.</summary>
internal sealed class OwnKey : IDisposable
{
    private readonly Func<string, KeyBinding> _register;
    private readonly string _text;
    private KeyBinding _key;
    private string _language;   // main thread, as the rest after the constructor

    /// <summary>Runs in <c>OnLoad</c> in a player's game.</summary>
    /// <param name="text">The key of its name in the mod's texts.</param>
    /// <param name="register">Registers it with that name.</param>
    public OwnKey(string text, Func<string, KeyBinding> register)
    {
        (_text, _register, _language) = (text, register, Game.Language);
        _key = Register();
        Client.Tick += OnTick;
    }

    public void Dispose()
    {
        Client.Tick -= OnTick;
        _key.Dispose();
    }

    private void OnTick(in TickInfo tick) => Step();   // only while a world runs

    /// <summary>Main thread: registers the key again when the game has another language.</summary>
    internal void Step()
    {
        var language = Game.Language;
        if (language == _language) return;
        _language = language;
        _key.Dispose();
        _key = Register();
    }

    private KeyBinding Register() => _register(Texts.In(_language)[_text]);
}
