using Kiln;

namespace KilnChestSorter.Find;

/// <summary>Names and distances above chests, in the size the player wants, seen through walls. Any thread.</summary>
/// <param name="size">The size in percent now.</param>
internal sealed class ChestLabels(Func<int> size)
{
    private const float Letters = 28, Height = 1.3f;   // the em on a screen of 1080 lines; metres above the chest

    private readonly Lock _gate = new();
    private volatile Label[] _labels = [];
    private IDisposable? _frames;

    /// <summary>Puts a label above a place until the result is disposed.</summary>
    public IDisposable Add(WorldPosition chest, string text)
    {
        var label = new Label(this, chest with { Y = chest.Y + Height }, text);
        lock (_gate)
        {
            _labels = [.. _labels, label];
            _frames ??= Events.On<RenderFrameEvent>(Draw);   // Kiln only draws while somebody listens
        }
        return label;
    }

    private void Remove(Label label)
    {
        lock (_gate)
        {
            _labels = [.. _labels.Where(l => l != label)];
            if (_labels.Length > 0) return;
            _frames?.Dispose();
            _frames = null;
        }
    }

    // Render thread.
    private void Draw(RenderFrameEvent e)
    {
        if (!e.PlayHudShown) return;
        var letters = Letters * size() / 100;
        var pixels = letters * Math.Min(e.Width / 1920, e.Height / 1080);
        foreach (var label in _labels)
        {
            if (!e.World.ToScreen(label.Place, out var at)) continue;
            e.PlayHud.GameText(at.X, at.Y - 2.1f * pixels, label.Text, GameTextStyle.PlayerName, letters, TextAlign.Center);
            e.PlayHud.GameText(at.X, at.Y - 0.9f * pixels, $"{e.World.DistanceTo(label.Place):0} m", GameTextStyle.PlayerName, letters * 0.8f, TextAlign.Center);
        }
    }

    private sealed class Label(ChestLabels owner, WorldPosition place, string text) : IDisposable
    {
        public WorldPosition Place => place;
        public string Text => text;
        public void Dispose() => owner.Remove(this);
    }
}
