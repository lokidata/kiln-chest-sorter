using Kiln;
using KilnChestSorter.Logic;

namespace KilnChestSorter;

/// <summary>The settings of the mod (<c>kiln/config/kiln-chest-sorter.json</c>).</summary>
public sealed class SorterConfig
{
#if ENGLISH_ONLY
    internal MessageLanguage Language => MessageLanguage.English;
#else
    [Comment("The language of the messages to players.")]
    public MessageLanguage Language { get; set; } = MessageLanguage.English;

    [Comment("Download the item names of other languages from https://assets.kiln.nexus, a file per language. Off: item names stay English.")]
    public bool DownloadItemNames { get; set; } = true;
#endif

    [Comment("Where players read the messages: Popup, Chat or Both. A player whose game shows no popups reads them in the chat.")]
    public MessageStyle Messages { get; set; } = MessageStyle.Popup;

    [Comment("Tell players which items found no room in the chests of their category.")]
    public bool FullChests { get; set; } = true;
}
