using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class CategoryStoreTests : IDisposable
{
    private const string DefaultFile = """{"categories": {"Default": {}}}""";
    private const string Wood = """{"categories": {"Wood": {}}}""";
    private const string Stones = """{"categories": {"Stones": {}}}""";

    private readonly string _folder = Directory.CreateTempSubdirectory("chest-sorter-").FullName;
    private readonly List<string> _infos = [];
    private readonly List<string> _errors = [];
    private readonly CategoryStore _store;
    private IReadOnlyList<ItemName> _items = [new(1, "Material_T1_Wood_Logs")];
    private DateTime _now = new(2026, 12, 26, 15, 0, 0);

    public CategoryStoreTests() =>
        _store = new CategoryStore(Own, Chestsort, DefaultFile, () => _items, _infos.Add, _errors.Add, () => _now);

    private string Own => Path.Combine(_folder, "data", "categories.json");
    private string Chestsort => Path.Combine(_folder, "chestsort_categories.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void First_start_copies_the_chestsort_file_and_leaves_it_untouched()
    {
        File.WriteAllText(Chestsort, Wood);
        _store.Start();
        Assert.Equal(["Wood"], _store.Current.Names);
        Assert.Equal(Wood, File.ReadAllText(Own));
        Assert.Equal(Wood, File.ReadAllText(Chestsort));
    }

    [Fact]
    public void First_start_without_a_chestsort_file_writes_the_defaults()
    {
        _store.Start();
        Assert.Equal(["Default"], _store.Current.Names);
        Assert.Equal(DefaultFile, File.ReadAllText(Own));
    }

    [Fact]
    public void An_existing_file_is_never_replaced()
    {
        WriteOwn(Stones);
        File.WriteAllText(Chestsort, Wood);
        _store.Start();
        Assert.Equal(["Stones"], _store.Current.Names);
        Assert.Equal(Stones, File.ReadAllText(Own));
    }

    [Fact]
    public void Refresh_reads_a_changed_file()
    {
        _store.Start();
        WriteOwn(Wood);
        Assert.True(_store.Refresh());
        Assert.Equal(["Wood"], _store.Current.Names);
    }

    [Fact]
    public void Refresh_reads_a_change_that_keeps_the_size()
    {
        WriteOwn("""{"categories": {"Aa": {}}}""");
        _store.Start();
        WriteOwn("""{"categories": {"Bb": {}}}""");
        File.SetLastWriteTimeUtc(Own, DateTime.UtcNow.AddSeconds(5));
        Assert.True(_store.Refresh());
        Assert.Equal(["Bb"], _store.Current.Names);
    }

    [Fact]
    public void Refresh_without_a_change_does_nothing()
    {
        _store.Start();
        var before = _store.Current;
        Assert.False(_store.Refresh());
        Assert.Same(before, _store.Current);
    }

    [Fact]
    public void An_invalid_file_keeps_the_previous_categories_and_reports_once()
    {
        WriteOwn(Wood);
        _store.Start();
        WriteOwn("{ broken");
        Assert.False(_store.Refresh());
        Assert.False(_store.Refresh());
        Assert.Equal(["Wood"], _store.Current.Names);
        Assert.Single(_errors);
    }

    [Fact]
    public void A_half_written_file_is_read_again_once_complete()
    {
        _store.Start();
        WriteOwn("");
        _store.Refresh();
        WriteOwn(Wood);
        Assert.True(_store.Refresh());
        Assert.Equal(["Wood"], _store.Current.Names);
    }

    [Fact]
    public void A_file_locked_by_an_editor_is_read_once_it_is_free_and_reported_once()
    {
        _store.Start();
        WriteOwn(Wood);
        using (new FileStream(Own, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(_store.Refresh());
            Assert.False(_store.Refresh());
        }
        Assert.Single(_errors);
        Assert.True(_store.Refresh());
        Assert.Equal(["Wood"], _store.Current.Names);
    }

    [Fact]
    public void A_deleted_file_keeps_the_previous_categories()
    {
        WriteOwn(Wood);
        _store.Start();
        File.Delete(Own);
        Assert.False(_store.Refresh());
        Assert.Equal(["Wood"], _store.Current.Names);
    }

    [Fact]
    public void An_invalid_file_at_start_uses_the_defaults_and_stays_on_disk()
    {
        WriteOwn("{ broken");
        _store.Start();
        Assert.Equal(["Default"], _store.Current.Names);
        Assert.Equal("{ broken", File.ReadAllText(Own));
        Assert.Single(_errors);
    }

    [Fact]
    public void Entries_that_match_no_item_are_logged()
    {
        WriteOwn("""{"categories": {"Wood": {"items": ["nope"]}}}""");
        _store.Start();
        Assert.Contains(_infos, line => line.Contains("Wood: nope"));
    }

    [Fact]
    public void Items_the_game_registers_after_the_start_are_found()
    {
        var known = _items;
        _items = [];
        WriteOwn("""{"categories": {"Wood": {"items": ["Material_T1_Wood_Logs"]}}}""");
        _store.Start();
        Assert.False(_store.Current.IsCategorised(1));
        Assert.DoesNotContain(_infos, line => line.Contains("match no item"));

        _items = known;
        Assert.True(_store.Refresh());
        Assert.True(_store.Current.IsCategorised(1));
        Assert.False(_store.Refresh());
    }

    [Fact]
    public void A_change_is_written_and_used_at_once()
    {
        WriteOwn(Wood);
        _store.Start();
        _store.Change(e => e.Move(_items[0], null, "Wood"));
        Assert.True(_store.Current.IsCategorised(1));
        Assert.True(CategorySet.Read(File.ReadAllText(Own), _items).IsCategorised(1));
        var used = _store.Current;
        Assert.False(_store.Refresh());
        Assert.Same(used, _store.Current);
        Assert.Equal(["backups", "categories.json"], Directory.GetFileSystemEntries(Path.GetDirectoryName(Own)!).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void A_change_keeps_what_was_just_edited_by_hand()
    {
        WriteOwn(Wood);
        _store.Start();
        WriteOwn("""{"categories": {"Wood": {}, "Ores": {}}}""");
        _store.Change(e => e.Add("Food"));
        Assert.Equal(["Wood", "Ores", "Food"], _store.Current.Names);
    }

    [Fact]
    public void A_refused_change_writes_nothing()
    {
        WriteOwn(Wood);
        _store.Start();
        Assert.Throws<EditException>(() => _store.Change(e => e.Add("Wood")));
        Assert.Equal(Wood, File.ReadAllText(Own));
        Assert.Empty(_store.Backups());
    }

    [Fact]
    public void An_invalid_file_is_not_changed()
    {
        WriteOwn("{ broken");
        _store.Start();
        Assert.NotNull(_store.Problem);
        Assert.Equal("file_invalid", Assert.Throws<EditException>(() => _store.Change(e => e.Add("Food"))).Code);
        Assert.Equal("{ broken", File.ReadAllText(Own));
        WriteOwn(Wood);
        _store.Refresh();
        Assert.Null(_store.Problem);
    }

    [Fact]
    public void Nothing_is_changed_before_the_game_has_registered_its_items()
    {
        _items = [];
        WriteOwn(Wood);
        _store.Start();
        Assert.Equal("not_ready", Assert.Throws<EditException>(() => _store.Change(e => e.Add("Food"))).Code);
    }

    [Fact]
    public void The_file_is_copied_before_the_first_change_and_after_a_pause()
    {
        WriteOwn(Wood);
        _store.Start();
        _store.Change(e => e.Add("One"));
        _now = _now.AddMinutes(9);
        _store.Change(e => e.Add("Two"));
        Assert.Equal(["categories-20261226-150000.json"], _store.Backups());
        _now = _now.AddMinutes(10);
        _store.Change(e => e.Add("Three"));
        Assert.Equal(["categories-20261226-151900.json", "categories-20261226-150000.json"], _store.Backups());
        Assert.Equal(Wood, File.ReadAllText(Backup("categories-20261226-150000.json")));
    }

    [Fact]
    public void Only_the_20_newest_copies_are_kept_and_other_files_stay()
    {
        WriteOwn(Wood);
        _store.Start();
        _store.Change(e => e.Add("First"));
        File.WriteAllText(Backup("mine.json"), Wood);
        for (var i = 0; i < 22; i++)
        {
            _now = _now.AddMinutes(11);
            _store.Change(e => e.Add($"C{i}"));
        }
        Assert.Equal(20, _store.Backups().Count);
        Assert.DoesNotContain("categories-20261226-150000.json", _store.Backups());
        Assert.True(File.Exists(Backup("mine.json")));
    }

    [Fact]
    public void Restoring_a_copy_keeps_a_copy_of_the_file_it_replaces()
    {
        WriteOwn(Wood);
        _store.Start();
        _store.Change(e => e.Add("Food"));
        _store.Restore("categories-20261226-150000.json");
        Assert.Equal(["Wood"], _store.Current.Names);
        Assert.Equal(["categories-20261226-150000-2.json", "categories-20261226-150000.json"], _store.Backups());
        _store.Restore("categories-20261226-150000-2.json");
        Assert.Equal(["Wood", "Food"], _store.Current.Names);
    }

    [Fact]
    public void Restoring_a_copy_repairs_an_invalid_file()
    {
        WriteOwn(Wood);
        _store.Start();
        _store.Change(e => e.Add("Food"));
        WriteOwn("{ broken");
        _store.Refresh();
        _now = _now.AddMinutes(1);
        _store.Restore("categories-20261226-150000.json");
        Assert.Null(_store.Problem);
        Assert.Equal(["Wood"], _store.Current.Names);
        Assert.Equal("{ broken", File.ReadAllText(Backup("categories-20261226-150100.json")));
    }

    [Theory]
    [InlineData("../categories.json")]
    [InlineData("categories-20200101-000000.json")]
    public void Only_a_listed_copy_can_be_restored(string name)
    {
        _store.Start();
        Assert.Equal("unknown_backup", Assert.Throws<EditException>(() => _store.Restore(name)).Code);
    }

    [Fact]
    public async Task The_server_does_not_wait_for_a_change_in_progress()
    {
        WriteOwn(Wood);
        _store.Start();
        using var entered = new ManualResetEventSlim();
        using var leave = new ManualResetEventSlim();
        var change = Task.Run(() => _store.Change(e => { entered.Set(); leave.Wait(); e.Add("Food"); }), TestContext.Current.CancellationToken);
        Assert.True(entered.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.False(_store.Refresh());   // on this thread: it would never return if it waited
        leave.Set();
        await change;
        Assert.Equal(["Wood", "Food"], _store.Current.Names);
    }

    private string Backup(string name) => Path.Combine(_folder, "data", "backups", name);

    private void WriteOwn(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Own)!);
        File.WriteAllText(Own, text);
    }
}
