using KilnChestSorter.Logic;

namespace KilnChestSorter.Tests;

public sealed class ConflictTests
{
    [Theory]
    [InlineData("chestsort.dll")]
    [InlineData("ChestSort.DLL")]
    public void The_chestsort_dll_is_a_conflict(string module) =>
        Assert.Equal(module, Conflict.Find(["ntdll.dll", module, "storage.dll"]));

    [Fact]
    public void Other_modules_are_not() => Assert.Null(Conflict.Find(["storage.dll", "KilnChestSorter.dll"]));
}
