using System.Globalization;
using System.Text.RegularExpressions;

namespace KilnChestSorter.Logic;

/// <summary>Dated copies of the category file, in a folder next to it.</summary>
/// <param name="file">The file to copy.</param>
/// <param name="now">The local time.</param>
public sealed partial class Backups(string file, Func<DateTime> now)
{
    private const int Kept = 20;
    private static readonly TimeSpan Pause = TimeSpan.FromMinutes(10);

    private readonly string _folder = Path.Combine(Path.GetDirectoryName(file)!, "backups");
    private DateTime? _changed;

    /// <summary>The names of the copies, newest first.</summary>
    public IReadOnlyList<string> Names() =>
        !Directory.Exists(_folder) ? [] : [.. Directory.EnumerateFiles(_folder).Select(f => Path.GetFileName(f)!)
            .Select(n => (Name: n, Match: Copy().Match(n))).Where(n => n.Match.Success)
            .OrderByDescending(n => n.Match.Groups["date"].Value, StringComparer.Ordinal)
            .ThenByDescending(n => n.Match.Groups["more"].Success ? int.Parse(n.Match.Groups["more"].Value, CultureInfo.InvariantCulture) : 1)
            .Select(n => n.Name)];

    /// <summary>The path of a listed copy; null for any other name.</summary>
    public string? Find(string name) => Names().Contains(name) ? Path.Combine(_folder, name) : null;

    /// <summary>Before a change: copies the file, unless the previous change is less than ten minutes old.</summary>
    public void BeforeChange()
    {
        if (_changed is not { } last || now() - last >= Pause) Take();
        _changed = now();
    }

    /// <summary>Copies the file now.</summary>
    public void Take()
    {
        Directory.CreateDirectory(_folder);
        var stem = $"categories-{now().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        var path = Path.Combine(_folder, stem + ".json");
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(_folder, $"{stem}-{i}.json");
        File.Copy(file, path);
        foreach (var old in Names().Skip(Kept)) File.Delete(Path.Combine(_folder, old));
    }

    [GeneratedRegex(@"^categories-(?<date>\d{8}-\d{6})(-(?<more>\d{1,4}))?\.json$")]
    private static partial Regex Copy();
}
