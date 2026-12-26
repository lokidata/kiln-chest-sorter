using System.Runtime.CompilerServices;
using System.Text.Json;

namespace KilnChestSorter.Tests;

public sealed class ManifestTests
{
    // Kiln.Sdk derives both from the services a mod uses, and a server refuses players without Kiln when "clients" is not none.
    // The popups with a place of their own are drawn in the player's game, so the mod can be installed there too.
    [Fact]
    public void Players_need_nothing_installed()
    {
        using var manifest = Manifest();
        Assert.Equal("both", manifest.RootElement.GetProperty("side").GetString());
        Assert.Equal("none", manifest.RootElement.TryGetProperty("clients", out var clients) ? clients.GetString() : "mod");
        Assert.False(manifest.RootElement.TryGetProperty("features", out _), "a feature only servers have would keep the mod out of a player's game");
    }

    // The launcher tells players about a new version from this, and links to the page.
    [Fact]
    public void New_versions_are_looked_for_in_the_public_repository()
    {
        using var manifest = Manifest();
        var updates = manifest.RootElement.GetProperty("updates");
        Assert.Equal("lokidata/kiln-chest-sorter", updates.GetProperty("repository").GetString());
        Assert.Equal("kiln-chest-sorter-{version}.zip", updates.GetProperty("asset").GetString());
        Assert.Equal("https://github.com/lokidata/kiln-chest-sorter", manifest.RootElement.GetProperty("url").GetString());
    }

    // The licences of what the mod took over ask for their text in every copy.
    [Theory]
    [InlineData("LICENSE")]
    [InlineData("THIRD-PARTY-NOTICES.md")]
    [InlineData("mod-icon.png")]
    public void The_mod_ships_its_licences_and_icon(string file) => Assert.True(File.Exists(Path.Combine(Output(), file)));

    // The release page takes its notes from here, so a version without notes is not ready.
    [Fact]
    public void The_changelog_has_notes_for_this_version()
    {
        using var manifest = Manifest();
        var version = manifest.RootElement.GetProperty("version").GetString();
        Assert.Contains($"\n## {version} ", File.ReadAllText(Path.Combine(Here(), "../../CHANGELOG.md")).ReplaceLineEndings("\n"));
    }

    private static JsonDocument Manifest() => JsonDocument.Parse(File.ReadAllText(Path.Combine(Output(), "kiln.mod.json")));

    private static string Output() =>
        Path.Combine(Here(), "../../src/KilnChestSorter/bin", new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name, "net10.0");

    private static string Here([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
