using Kiln;
using KilnChestSorter.Logic;
using Texts = KilnChestSorter.Logic.Texts;

namespace KilnChestSorter.InGame;

/// <summary>Offers <see cref="CategoryWindow"/> in Kiln menu > Server to the players: everyone may look, some may change the categories.</summary>
public static class CategoryMenu
{
    /// <summary>The right to change the categories in game: administrators have it, others get it in Kiln's permissions.</summary>
    public const string EditRight = "kiln-chest-sorter.edit";

    /// <summary>The right to see the categories in game: everybody has it, until it is taken away in Kiln's permissions.</summary>
    public const string ViewRight = "kiln-chest-sorter.view";

    /// <summary>The title of the window. The pause menu stops a world hosted offline, so a window opened from there stays empty:
    /// only its title can say so.</summary>
    /// <param name="language">Its language.</param>
    /// <param name="hosted">The world runs in a player's game.</param>
    public static string Title(string language, bool hosted)
    {
        var texts = Texts.In(language);
        return hosted ? string.Format(texts["game.hosted_title"], texts["page.title"]) : texts["page.title"];
    }

    /// <summary>Offers the window. Tick thread.</summary>
    /// <param name="store">The categories.</param>
    /// <param name="names">The translated item names.</param>
    /// <param name="language">The language of the window's title, which is the same for everyone.</param>
    /// <param name="changed">Called after a change, on any thread.</param>
    /// <param name="info">Takes a line for the log.</param>
    /// <returns>The window; null where this Kiln has no server windows.</returns>
    public static CategoryWindow? Start(CategoryStore store, ItemNames names, string language, Action changed, Action<string> info)
    {
        Permissions.Register(EditRight, PermissionLevel.Admin, "Change the chest categories in game");
        Permissions.Register(ViewRight, PermissionLevel.Everyone, "See the chest categories in game");
        if (!Capabilities.Is("ui.server_windows")) return null;
        var window = new CategoryWindow(store, names, viewer => Players.LanguageOf(viewer.Player) ?? Languages.English,
            viewer => Permissions.Has(viewer.Player, EditRight), changed, info);
        var title = Title(language, hosted: Mods.Side == ModSide.Client);
#pragma warning disable KILN121   // asked above
        ServerUi.Register(new ServerWindow
        {
            Id = "categories",
            Title = title,
            Visible = viewer => Permissions.Has(viewer.Player, ViewRight) || Permissions.Has(viewer.Player, EditRight),
            Page = window.Page,
            Submit = submit => window.Press(submit.Viewer, submit.Button, submit.Text),
        });
#pragma warning restore KILN121
        info($"page in Kiln menu > Server: {title}");
        return window;
    }
}
