using System.Globalization;
using System.Text.Json;

namespace KilnChestSorter.Logic;

/// <summary>The names of items in the languages of the game. A dedicated server only knows the English ones, so the others
/// come from Kiln's public service, a file per language, and stay on disk. Any thread.</summary>
/// <param name="folder">Where the files stay.</param>
/// <param name="download">Gets the service's file for a language.</param>
/// <param name="enabled">False when the owner of the server switched downloads off.</param>
/// <param name="info">Takes a line for the log.</param>
/// <param name="now">The local time; the computer's when left out.</param>
public sealed class ItemNames(string folder, Func<string, Task<string>> download, Func<bool> enabled, Action<string> info, Func<DateTime>? now = null)
{
    private static readonly TimeSpan Fresh = TimeSpan.FromDays(7);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);
    private static readonly IReadOnlyDictionary<uint, string> None = new Dictionary<uint, string>();

    private readonly Lock _gate = new();
    private readonly Dictionary<string, (Task<Loaded> Task, DateTime Asked)> _languages = [];
    private readonly Func<DateTime> _now = now ?? (() => DateTime.Now);

    /// <summary>The names of a language by item id. None for English, an unknown language, or when they cannot be had.</summary>
    public async Task<IReadOnlyDictionary<uint, string>> Load(string language)
    {
        if (!enabled() || language == Languages.English || !Languages.All.Contains(language)) return None;
        Task<Loaded> task;
        lock (_gate)
        {
            if (!_languages.TryGetValue(language, out var known) || IsOld(known.Task, known.Asked))
                _languages[language] = known = (Get(language), _now());
            task = known.Task;
        }
        return (await task.ConfigureAwait(false)).Names;
    }

    /// <summary>An item's name when its language is loaded; null otherwise. Never waits: it only starts loading.</summary>
    public string? Name(string language, uint item)
    {
        var names = Load(language);
        return names.IsCompletedSuccessfully ? names.Result.GetValueOrDefault(item) : null;
    }

    private bool IsOld(Task<Loaded> task, DateTime asked) =>
        task.IsCompleted && _now() - asked >= (task.Result.Current ? Fresh : RetryAfter);

    private async Task<Loaded> Get(string language)
    {
        await Task.Yield();   // the disk is not read on the caller's thread, nor under the lock
        var path = Path.Combine(folder, language + ".json");
        IReadOnlyDictionary<uint, string>? kept = null;
        try
        {
            if (File.Exists(path))
            {
                kept = Read(await File.ReadAllTextAsync(path).ConfigureAwait(false));
                if (kept != null && _now() - File.GetLastWriteTime(path) < Fresh) return new Loaded(kept, true);
            }
            var text = await download(language).ConfigureAwait(false);
            var names = Read(text) ?? throw new InvalidDataException("the answer is not a list of names");
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(path + ".tmp", text).ConfigureAwait(false);
            File.Move(path + ".tmp", path, overwrite: true);
            File.SetLastWriteTime(path, _now());
            info($"{names.Count} item names downloaded in {language}");
            return new Loaded(names, true);
        }
        catch (Exception e)   // whatever went wrong, the English names do
        {
            info($"no new item names in {language}, {(kept == null ? "the English ones" : "the ones on disk")} are used: {e.Message}");
            return new Loaded(kept ?? None, false);
        }
    }

    private static IReadOnlyDictionary<uint, string>? Read(string json)
    {
        try
        {
            using var file = JsonDocument.Parse(json);
            var names = new Dictionary<uint, string>();
            foreach (var item in file.RootElement.GetProperty("names").GetProperty("items").EnumerateObject())
                if (item.Value.ValueKind == JsonValueKind.String && item.Value.GetString() is { Length: > 0 } name &&
                    uint.TryParse(item.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) names[id] = name;
            return names.Count > 0 ? names : null;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private sealed record Loaded(IReadOnlyDictionary<uint, string> Names, bool Current);
}
