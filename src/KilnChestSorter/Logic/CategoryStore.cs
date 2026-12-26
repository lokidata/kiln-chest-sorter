namespace KilnChestSorter.Logic;

/// <summary>The category file on disk: made at the first start, read again when it changes, changed for the panel.
/// <see cref="Refresh"/> runs on the server's tick and never waits; the changes run on another thread.</summary>
/// <param name="path">The mod's own file.</param>
/// <param name="importPath">chestsort's file: copied at the first start when it exists, never written.</param>
/// <param name="defaults">The text of the default categories.</param>
/// <param name="items">Every item the game knows by now: none at first, so the file is read again when their number changes. Asked on the tick only.</param>
/// <param name="info">Takes a line for the log.</param>
/// <param name="error">Takes an error for the log.</param>
/// <param name="now">The local time; the computer's when left out.</param>
public sealed class CategoryStore(string path, string importPath, string defaults, Func<IReadOnlyList<ItemName>> items,
    Action<string> info, Action<string> error, Func<DateTime>? now = null)
{
    private readonly Lock _gate = new();
    private readonly Backups _backups = new(path, now ?? (() => DateTime.Now));
    private (DateTime Written, long Size, int Items)? _seen;
    private volatile string? _problem;
    private volatile CategorySet _current = CategorySet.Read(defaults, items());
    private volatile IReadOnlyList<ItemName> _known = [];

    /// <summary>The categories in use. The defaults until <see cref="Start"/>.</summary>
    public CategorySet Current => _current;

    /// <summary>The items the file was last read with; none until the game has registered them.</summary>
    public IReadOnlyList<ItemName> KnownItems => _known;

    /// <summary>Why the file cannot be read now; null when it was.</summary>
    public string? Problem => _problem;

    /// <summary>Makes the file when it is missing, and reads it.</summary>
    public void Start()
    {
        try
        {
            if (!File.Exists(path)) Create();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error($"cannot create {path}: {e.Message}");
        }
        Refresh();
    }

    /// <summary>Reads the file when it or the number of known items changed. A file that cannot be read keeps the categories in use.</summary>
    /// <returns>True when the categories were replaced.</returns>
    public bool Refresh()
    {
        if (!_gate.TryEnter()) return false;   // a change is being written: it reads the file itself
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) return false;
            var known = items();
            var seen = (file.LastWriteTimeUtc, file.Length, known.Count);
            if (seen == _seen) return false;
            _seen = seen;
            _known = known;
            Use(CategorySet.Read(File.ReadAllText(path), known));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CategoryFileException)
        {
            if (e is not CategoryFileException) _seen = null;   // locked by an editor, perhaps: try again next time
            if (e.Message != _problem) error($"cannot read {path}, the previous categories stay in use: {e.Message}");
            _problem = e.Message;
            return false;
        }
        finally
        {
            _gate.Exit();
        }

        if (_seen is { Items: 0 }) return true;   // the game has not registered its items yet: read again when it has
        info($"{Current.Names.Count} categories read from {path}, {_seen?.Items} items known");
        if (Current.UnknownEntries.Count > 0)
            info($"{Current.UnknownEntries.Count} entries match no item: {string.Join("; ", Current.UnknownEntries)}");
        return true;
    }

    /// <summary>The text of the file.</summary>
    public string Text()
    {
        lock (_gate) return File.ReadAllText(path);
    }

    /// <summary>The names of the backup copies, newest first.</summary>
    public IReadOnlyList<string> Backups()
    {
        lock (_gate) return _backups.Names();
    }

    /// <summary>Changes the file and uses the result at once.</summary>
    /// <exception cref="EditException">The change cannot be made; the file is as before.</exception>
    public void Change(Action<CategoryEdit> change)
    {
        lock (_gate)
        {
            var known = Ready();
            string text;
            try
            {
                var edit = new CategoryEdit(File.ReadAllText(path), known);
                change(edit);
                text = edit.ToString();
            }
            catch (CategoryFileException)
            {
                throw new EditException("file_invalid");
            }
            _backups.BeforeChange();
            Write(text, known);
        }
    }

    /// <summary>Puts a backup copy back, after a copy of the file it replaces.</summary>
    /// <exception cref="EditException">There is no such copy, or it is not a category file.</exception>
    public void Restore(string name)
    {
        lock (_gate)
        {
            if (_backups.Find(name) is not { } copy) throw new EditException("unknown_backup");
            var known = Ready();
            var text = File.ReadAllText(copy);
            try
            {
                CategorySet.Read(text, known);
            }
            catch (CategoryFileException)
            {
                throw new EditException("backup_invalid");
            }
            if (File.Exists(path)) _backups.Take();
            Write(text, known);
        }
    }

    // Before the first items, an edit could not tell what a category holds.
    private IReadOnlyList<ItemName> Ready() => _known.Count > 0 ? _known : throw new EditException("not_ready");

    private void Write(string text, IReadOnlyList<ItemName> known)
    {
        var set = CategorySet.Read(text, known);
        var draft = path + ".tmp";
        File.WriteAllText(draft, text);
        File.Move(draft, path, overwrite: true);
        var file = new FileInfo(path);
        _seen = (file.LastWriteTimeUtc, file.Length, known.Count);
        Use(set);
    }

    private void Use(CategorySet set)
    {
        _current = set;
        _problem = null;
    }

    private void Create()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(importPath))
        {
            File.Copy(importPath, path);
            info($"categories imported from {importPath}");
        }
        else
        {
            File.WriteAllText(path, defaults);
            info($"default categories written to {path}");
        }
    }
}
