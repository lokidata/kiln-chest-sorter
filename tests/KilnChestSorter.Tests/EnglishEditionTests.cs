#if ENGLISH_ONLY
using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

/// <summary>The edition for Nexus Mods: <c>dotnet test -p:EnglishOnly=true --filter EnglishEdition</c>.</summary>
public sealed class EnglishEditionTests
{
    [Fact]
    public void It_speaks_English_only() => Assert.Equal([Languages.English], Languages.All);

    [Fact]
    public void Another_language_gets_the_English_texts() => Assert.Same(Texts.In(Languages.English), Texts.In("fr-fr"));

    [Fact]
    public void Every_setting_is_English() => Assert.All(Enum.GetValues<MessageLanguage>(), s => Assert.Equal(Languages.English, Languages.Code(s)));

    [Fact]
    public async Task No_item_names_are_asked_for()
    {
        var asked = false;
        var names = new ItemNames("nowhere", _ => { asked = true; return Task.FromResult(""); }, () => true, _ => { });
        Assert.Empty(await names.Load("fr-fr"));
        Assert.False(asked);
    }
}
#endif
