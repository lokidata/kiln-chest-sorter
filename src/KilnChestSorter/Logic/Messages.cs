namespace KilnChestSorter.Logic;

/// <summary>A message to a player.</summary>
/// <param name="Text">The line for the chat.</param>
/// <param name="Popup">The text for a popup, in lines that fit.</param>
/// <param name="IsWarning">True when the player may want to do something about it.</param>
public sealed record PlayerMessage(string Text, string Popup, bool IsWarning);

/// <summary>What the mod tells players.</summary>
public static class Messages
{
    private const int MaxNames = 5, MaxOfCategory = 3;

    /// <summary>What was put away; null when nothing was.</summary>
    /// <param name="language">The language of the line.</param>
    /// <param name="moved">What went into named chests, by category.</param>
    /// <param name="stacked">How many items the game's own quick stack put onto existing stacks.</param>
    public static PlayerMessage? Sorted(MessageLanguage language, IEnumerable<(string Category, int Count)> moved, int stacked = 0)
    {
        var texts = Texts.In(Languages.Code(language));
        var totals = moved.GroupBy(m => m.Category).Select(g => (Category: g.Key, Count: g.Sum(m => m.Count))).Where(t => t.Count > 0)
            .Select(t => $"{t.Category} ({t.Count})").ToList();
        if (stacked > 0) totals.Add($"{texts["chat.stacks"]} ({stacked})");
        return totals.Count == 0 ? null : Compose(texts["chat.sorted"], totals, 0, isWarning: false);
    }

    /// <summary>The items that stayed in the bag because no category holds them; null when there are none.</summary>
    public static PlayerMessage? Uncategorised(MessageLanguage language, IReadOnlyList<string> itemNames)
    {
        if (itemNames.Count == 0) return null;
        return Compose(Texts.In(Languages.Code(language))["chat.uncategorised"], [.. itemNames.Take(MaxNames)], Math.Max(0, itemNames.Count - MaxNames), isWarning: true);
    }

    /// <summary>What found no room in the chests of its category; null when everything did.</summary>
    /// <param name="language">The language of the line.</param>
    /// <param name="full">The stacks that stayed, with the name of their item.</param>
    public static PlayerMessage? Full(MessageLanguage language, IEnumerable<(string Category, string Item, int Count)> full)
    {
        var entries = full.GroupBy(f => f.Category).Select(category =>
        {
            var items = category.GroupBy(f => f.Item).Select(item => $"{item.Sum(f => f.Count)} {item.Key}").ToList();
            return $"{category.Key} ({Popup.Join(items.Take(MaxOfCategory), Math.Max(0, items.Count - MaxOfCategory))})";
        }).ToList();
        return entries.Count == 0 ? null : Compose(Texts.In(Languages.Code(language))["chat.full"], entries, 0, isWarning: true);
    }

    /// <summary>A slot could not be locked: Kiln protects no more of them.</summary>
    public static PlayerMessage LockRefused(MessageLanguage language) => Compose(Texts.In(Languages.Code(language))["chat.lock_refused"], [], 0, isWarning: true);

    private static PlayerMessage Compose(string template, IReadOnlyList<string> entries, int left, bool isWarning) =>
        new(template.Replace("{0}", Popup.Join(entries, left)), Popup.Layout(template, entries, left), isWarning);
}
