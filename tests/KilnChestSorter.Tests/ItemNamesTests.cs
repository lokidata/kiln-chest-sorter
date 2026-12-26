using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class ItemNamesTests : IDisposable
{
    private const string French = """{"format": 1, "names": {"items": {"623229764": "Pioche en pierre", "x": "?", "5": 7}, "skills": {"6": "Saut"}}}""";

    private readonly string _folder = Path.Combine(Directory.CreateTempSubdirectory("item-names-").FullName, "names");
    private readonly List<string> _asked = [];
    private readonly List<string> _logged = [];
    private Func<Task<string>> _answer = () => Task.FromResult(French);
    private DateTime _now = new(2026, 12, 26, 15, 0, 0);
    private bool _on = true;

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);

    [Fact]
    public async Task The_names_of_a_language_are_downloaded_once()
    {
        var names = Names();
        var french = await names.Load("fr-fr");
        Assert.Equal("Pioche en pierre", french[623229764]);
        Assert.Single(french);
        await names.Load("fr-fr");
        await Names().Load("fr-fr");   // another start of the server
        Assert.Equal(["fr-fr"], _asked);
    }

    [Fact]
    public async Task Names_older_than_a_week_are_downloaded_again()
    {
        var names = Names();
        await names.Load("fr-fr");
        _answer = () => Task.FromResult(French.Replace("Pioche en pierre", "Pioche"));
        _now = _now.AddDays(8);
        Assert.Equal("Pioche", (await names.Load("fr-fr"))[623229764]);
    }

    [Fact]
    public async Task Old_names_are_used_while_the_service_does_not_answer()
    {
        await Names().Load("fr-fr");
        _now = _now.AddDays(8);
        _answer = () => throw new HttpRequestException("down");
        Assert.Equal("Pioche en pierre", (await Names().Load("fr-fr"))[623229764]);
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("[]")]
    [InlineData("""{"names": {"items": 3}}""")]
    [InlineData("""{"names": {"items": {}}}""")]
    public async Task An_answer_that_is_not_a_list_of_names_is_not_kept(string answer)
    {
        _answer = () => Task.FromResult(answer);
        Assert.Empty(await Names().Load("fr-fr"));
        Assert.False(File.Exists(Path.Combine(_folder, "fr-fr.json")));
        Assert.Single(_logged);
    }

    [Fact]
    public async Task A_failure_is_tried_again_after_ten_minutes()
    {
        var names = Names();
        _answer = () => throw new TaskCanceledException("slow");
        Assert.Empty(await names.Load("fr-fr"));
        Assert.Empty(await names.Load("fr-fr"));
        Assert.Single(_asked);
        _now = _now.AddMinutes(11);
        _answer = () => Task.FromResult(French);
        Assert.Single(await names.Load("fr-fr"));
    }

    [Theory]
    [InlineData("en-us")]
    [InlineData("xx-xx")]
    [InlineData("../fr-fr")]
    public async Task Nothing_is_asked_for_English_or_an_unknown_language(string language)
    {
        Assert.Empty(await Names().Load(language));
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Nothing_is_asked_when_downloads_are_off()
    {
        _on = false;
        Assert.Empty(await Names().Load("fr-fr"));
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task A_name_is_there_once_its_language_is_loaded()
    {
        var names = Names();
        var answer = new TaskCompletionSource<string>();
        _answer = () => answer.Task;
        Assert.Null(names.Name("fr-fr", 623229764));   // asks for the language, does not wait
        answer.SetResult(French);
        await names.Load("fr-fr");
        Assert.Equal("Pioche en pierre", names.Name("fr-fr", 623229764));
        Assert.Null(names.Name("fr-fr", 1));
    }

    private ItemNames Names() => new(_folder, language => { _asked.Add(language); return _answer(); }, () => _on, _logged.Add, () => _now);
}
