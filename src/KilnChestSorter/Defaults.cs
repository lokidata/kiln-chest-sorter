namespace KilnChestSorter;

/// <summary>Files that ship inside the mod.</summary>
public static class Defaults
{
    /// <summary>The default categories: chestsort's, by bjck (MIT, THIRD-PARTY-NOTICES.md).</summary>
    public static string Categories
    {
        get
        {
            using var stream = typeof(Defaults).Assembly.GetManifestResourceStream("categories.json")!;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
