namespace KilnChestSorter.Logic;

/// <summary>What became of a stack on its way into a chest.</summary>
/// <param name="Count">How many items moved.</param>
/// <param name="IsFull">The rest stayed because the chest has no room for it, not for another reason.</param>
public readonly record struct Moved(int Count, bool IsFull);

/// <summary>What the sorter needs from the game. Players and chests are entity ids. Everything runs on the tick thread.</summary>
public interface IGame
{
    /// <summary>The stacks of a player's backpack; not the action bar, not worn or held items.</summary>
    IReadOnlyList<BagStack> Bag(uint player);

    /// <summary>The name players gave a chest; null without one.</summary>
    string? ChestName(uint chest);

    /// <summary>True when the chest holds some of the item.</summary>
    bool Holds(uint chest, uint item);

    /// <summary>Keeps an item in the player's bag during the game's own quick stacks, until disposed; null when it cannot.</summary>
    IDisposable? Protect(uint player, uint item);

    /// <summary>Moves a stack into a chest, or the part that fits.</summary>
    Task<Moved> Move(uint player, BagStack stack, uint chest);

    /// <summary>Runs the game's quick stack into a chest.</summary>
    /// <returns>How many items moved.</returns>
    Task<int> QuickStack(uint player, uint chest);

    /// <summary>The name players see for an item.</summary>
    string ItemName(uint item);

    /// <summary>Shows a player a message.</summary>
    void Tell(uint player, PlayerMessage message);

    /// <summary>Writes a line to the log.</summary>
    void Log(string text);
}
