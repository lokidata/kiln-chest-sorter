#pragma warning disable KILNX033   // the game look of Kiln, still experimental
using System.Diagnostics;
using Kiln;
using KilnChestSorter.Logic;
using Texts = KilnChestSorter.Logic.Texts;

namespace KilnChestSorter.Popups;

/// <summary>
/// The popups at a place of the player's own, for players who installed the mod in their game too. The server sends them
/// the message, and their game draws it with their settings. Everyone else has Kiln's popups.
/// </summary>
internal sealed class OwnPopups : IDisposable
{
    private const GameTextStyle TitleStyle = GameTextStyle.UiListName, BodyStyle = GameTextStyle.UiSecondary;
    private const UiLayer Over = UiLayer.Foreground;
    private const int ShadowSteps = 6;
    private static readonly UiNineSliceOptions Whole = new() { Stretch = true };

    private readonly Logger _log;
    private readonly ModConfig<PopupSettings> _settings;
    private readonly NetChannel _channel;
    private readonly PopupQueue _queue = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Lock _gate = new();
    private volatile bool _disposed;
    private bool _drawing;
    private bool _told;   // render thread: the log has the place of these popups

    /// <summary>Runs in <c>OnLoad</c>, on a server and in a player's game.</summary>
    public OwnPopups(string id, Logger log)
    {
        _log = log;
        _settings = Config.Register<PopupSettings>(ConfigKind.Common, "popup");   // the server reads the corner of each player
        _channel = Network.Channel($"{id}:popup", "1", required: false).Register<PopupMessage>((message, _) => Receive(message), NetDirection.ToClient);
        _settings.Changed += OnChanged;
        LogState();
    }

    /// <summary>Server: has the player's game draw a popup; false when the player has no place of their own.</summary>
    public bool Show(EntityId player, PlayerMessage message)
    {
        var corner = _settings.PlayerValue<PopupCorner>(player, "corner");
        if (corner == PopupCorner.Default || Network.PeerOf(player)?.HasChannel(_channel.Name) != true) return false;
        var sent = _channel.SendTo(player, new PopupMessage(message.Popup, message.IsWarning));
        _log.Info($"popups: {(sent ? "one sent" : "none could be sent")} to player {player.Value}'s own game, corner {corner}");
        return sent;
    }

    /// <summary>Server: how long the player wants popups to stay; the default without the mod in their game.</summary>
    public int SecondsOf(EntityId player) => _settings.PlayerValue<int>(player, "seconds");

    public void Dispose()
    {
        _disposed = true;
        _settings.Changed -= OnChanged;
        _channel.Dispose();
        StopDrawing();
    }

    private void Receive(PopupMessage message)
    {
        _log.Info($"popups: one received, {State()}");
        if (!Ui.Available) return;
        _queue.Add(message.Text, message.IsWarning, _clock.Elapsed, _settings.Value.Seconds);
        StartDrawing();
    }

    // A sample shows the player what their change does.
    private void OnChanged(ConfigChangedEvent e)
    {
        LogState();
        if (!Ui.Available) return;   // a server
        var texts = Texts.In(Game.Language);
        var sample = texts["chat.sorted"].Replace("{0}", $"{texts["chat.stacks"]} (100)");
        if (_settings.Value.Placement.IsOwn)
        {
            _queue.Sample(sample, _clock.Elapsed, _settings.Value.Seconds);
            StartDrawing();
        }
        else Hud.Toast(sample, ToastKind.Success, _settings.Value.Seconds);
    }

    private void LogState() => _log.Info($"popups: {State()}");

    private string State() => $"corner {_settings.Value.Corner}, {(Ui.Available ? "drawn by this game" : "no overlay here")}";

    // Kiln only draws its overlay while somebody listens to Ui.Frame.
    private void StartDrawing()
    {
        UiGameLook.PlaySound(UiSound.Notice);   // as Kiln's own
        lock (_gate)
        {
            if (_drawing || _disposed) return;
            _drawing = true;
            Ui.Frame += Draw;
        }
    }

    private void StopDrawing()
    {
        lock (_gate)
        {
            if (!_drawing) return;
            _drawing = false;
            Ui.Frame -= Draw;
        }
    }

    // Render thread.
    private void Draw(UiDraw ui)
    {
        try
        {
            var popups = _queue.Visible(_clock.Elapsed);
            if (popups.Count == 0)
            {
                StopDrawing();
                _told = false;
                return;
            }
            var scale = UiGameLook.Scale.Scale;
            var letters = UiGameLook.Tokens.TextScale;
            var cards = popups.Select(p => PopupCard.Of(p.Text, letters, t => Width(ui, t, TitleStyle, PopupCard.TitleSize * letters) / scale,
                t => Width(ui, t, BodyStyle, PopupCard.BodySize * letters) / scale)).ToList();
            var boxes = PopupLayout.Layout(_settings.Value.Placement, ui.Width, ui.Height, scale, [.. cards.Select(c => (c.Width * scale, c.Height * scale))]);
            if (!_told) _log.Info($"popups: {boxes.Count} of {popups.Count} on a screen of {ui.Width}x{ui.Height}, scale {scale}: {string.Join(", ", boxes)}");
            _told = true;
            var texts = Texts.In(Game.Language);
            for (var i = 0; i < boxes.Count; i++)
                Draw(ui, cards[i], boxes[i], boxes[i].Scale, boxes[i].Scale * scale, texts[popups[i].IsWarning ? "popup.warning" : "popup.success"], popups[i]);
        }
        catch (Exception e)
        {
            _log.Error(e, "drawing a popup failed");
            StopDrawing();
        }
    }

    // As draw_toast of Kiln (native/services/ui/window_skin.cpp). s: pixels per unit; size: the player's own.
    private static void Draw(UiDraw ui, PopupCard card, PopupBox box, float size, float s, string caption, VisiblePopup popup)
    {
        var colors = UiGameLook.Tokens;
        Color Shown(Color c, double part = 1) => c.WithAlpha((byte)(c.A * popup.Opacity * part));
        var tone = Shown(colors[popup.IsWarning ? UiToken.Warn : UiToken.Ok]);
        var (x, y, right, bottom) = (box.X, box.Y, box.X + box.Width, box.Y + box.Height);

        for (var i = 1; i <= ShadowSteps; i++)
        {
            var grow = 15 * s * 0.6f * i / ShadowSteps;
            ui.DrawRect(Over, x - grow, y + 5 * s - grow, right + grow, bottom + 5 * s + grow, Shown(Color.FromRgba(0x10141d66), 1.0 / ShadowSteps), grow);
        }
        ui.DrawRect(Over, x, y, right, bottom, Shown(colors[UiToken.Toast]));
        ui.DrawRect(Over, x, y, right, bottom, Shown(colors[UiToken.ToastEdge]), 0, Math.Max(1, s));
        ui.DrawRect(Over, x, y, x + PopupCard.EdgeWidth * s, bottom, tone);

        var (iconX, iconY, iconSize) = (x + PopupCard.IconX * s, y + PopupCard.IconY * s, PopupCard.IconSize * s);
        if (UiGameLook.ArtAt(popup.IsWarning ? "icons.genericIcons.warningTriangle" : "icons.genericIcons.checkmark") is { } icon)
            ui.NineSlice(icon, iconX, iconY, iconX + iconSize, iconY + iconSize, tone, Over, Whole);

        void Lines(IEnumerable<string> lines, float top, GameTextStyle style, float letters, Color color)
        {
            foreach (var line in lines)
            {
                Text(ui, line, x + PopupCard.TextX * s, y + (top + card.LineHeight(letters) / 2) * s, style, letters * card.TextScale * size, color);
                top += card.LineHeight(letters);
            }
        }
        Lines([caption], card.CaptionY, GameTextStyle.UiCaption, PopupCard.CaptionSize, tone);
        Lines(card.Title, card.TitleY, TitleStyle, PopupCard.TitleSize, Shown(colors[UiToken.Ink]));
        Lines(card.Body, card.BodyY, BodyStyle, PopupCard.BodySize, Shown(colors[UiToken.Sub]));

        var (sparkX, sparkY, radius) = (right - PopupCard.SparkX * s, y + PopupCard.SparkY * s, PopupCard.SparkRadius * s);
        for (var row = -radius; row < radius; row++)   // the diamond, a line of pixels at a time
        {
            var half = radius - Math.Abs(row);
            ui.DrawRect(Over, sparkX - half, sparkY + row, sparkX + half, sparkY + row + 1, Shown(colors[UiToken.Ember]));
        }
    }

    private static float Width(UiDraw ui, string text, GameTextStyle style, float letters) => ui.MeasureStyledText(text, style, letters).Width;

    private static void Text(UiDraw ui, string text, float x, float middle, GameTextStyle style, float letters, Color color)
    {
        var type = UiGameLook.Tokens.TypeOf(style);
        using (ui.TokenOverride(new UiTokenOverride().SetColor(UiToken.Ink, color).SetType(style, type with { Color = UiToken.Ink })))
            ui.StyledText(x, middle - ui.MeasureStyledText(text, style, letters).Height / 2, text, style, letters, layer: Over);
    }
}
