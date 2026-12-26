namespace KilnChestSorter.Logic;

/// <summary>A popup to draw now.</summary>
/// <param name="Text">Its lines.</param>
/// <param name="IsWarning">True for a warning.</param>
/// <param name="Opacity">From 0 to 1.</param>
public readonly record struct VisiblePopup(string Text, bool IsWarning, double Opacity);

/// <summary>The popups on the screen of a player. Any thread.</summary>
public sealed class PopupQueue
{
    private const int Most = 6;

    private readonly Lock _gate = new();
    private readonly List<Entry> _entries = [];   // the oldest first

    /// <summary>Adds a message.</summary>
    public void Add(string text, bool isWarning, TimeSpan now, double seconds) =>
        Add(new Entry(text, isWarning, false, now, now + TimeSpan.FromSeconds(seconds)));

    /// <summary>Shows for a moment what a popup looks like, in place of the last sample.</summary>
    public void Sample(string text, TimeSpan now, double seconds)
    {
        lock (_gate)
        {
            _entries.RemoveAll(e => e.IsSample);
            Add(new Entry(text, false, true, now, now + TimeSpan.FromSeconds(seconds)));
        }
    }

    /// <summary>What to draw, the newest first; empty when nothing is left.</summary>
    public IReadOnlyList<VisiblePopup> Visible(TimeSpan now)
    {
        lock (_gate)
        {
            _entries.RemoveAll(e => now >= e.Until);
            return [.. _entries.AsEnumerable().Reverse().Select(e => new VisiblePopup(e.Text, e.IsWarning, Opacity(e, now)))];
        }
    }

    private void Add(Entry entry)
    {
        lock (_gate)
        {
            if (_entries.Count == Most) _entries.RemoveAt(0);
            _entries.Add(entry);
        }
    }

    // As Kiln's own popups: in within 0.2 s, out during the last 0.5 s.
    private static double Opacity(Entry e, TimeSpan now) =>
        Math.Clamp(Math.Min((now - e.From).TotalSeconds / 0.2, (e.Until - now).TotalSeconds / 0.5), 0, 1);

    private sealed record Entry(string Text, bool IsWarning, bool IsSample, TimeSpan From, TimeSpan Until);
}
