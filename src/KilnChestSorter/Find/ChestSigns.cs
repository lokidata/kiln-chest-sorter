#pragma warning disable KILN121   // each part asks for its capability here
using Kiln;
using KilnChestSorter.Logic;
using Texts = KilnChestSorter.Logic.Texts;

namespace KilnChestSorter.Find;

/// <summary>A glow around a chest and a label above it, as the player wants them. The game's main thread only.</summary>
/// <param name="settings">The player's settings now.</param>
internal sealed class ChestSigns(Func<FindSettings> settings) : IChestSigns
{
    private readonly ChestLabels _labels = new(() => settings().LabelSize);

    public IDisposable? Light(NearbyChest chest, TimeSpan time)
    {
        var (now, entity) = (settings(), new EntityId(chest.Id));
        List<IDisposable> parts = [.. new IDisposable?[] { now.Glow ? Glow(entity, now, time) : null, now.Label ? Label(chest, entity, _labels) : null }.OfType<IDisposable>()];
        return parts.Count == 0 ? null : new Parts(parts);
    }

    internal static Color ColourOf(GlowColour colour) => Color.FromRgba(colour switch
    {
        GlowColour.Green => 0x5fd35fff,
        GlowColour.Blue => 0x4da6ffff,
        GlowColour.Red => 0xff5a4dff,
        GlowColour.White => 0xffffffff,
        _ => 0xffc440ff,
    });

    private static WorldOutline? Glow(EntityId chest, FindSettings now, TimeSpan time) => !Ui.World.OutlinesAvailable ? null
        : Ui.World.Outline(chest, new OutlineOptions
        {
            Color = ColourOf(now.Colour),
            Pulse = true,
            Duration = time,
            ThroughWalls = now.ThroughWalls && Ui.World.ThroughWallsAvailable,
        });

    private static IDisposable? Label(NearbyChest chest, EntityId entity, ChestLabels labels) => ClientItems.Position(entity) is not { } position ? null
        : labels.Add(position, string.IsNullOrWhiteSpace(chest.Name) ? Texts.In(Game.Language)["find.chest"] : chest.Name);

    private sealed class Parts(List<IDisposable> parts) : IDisposable
    {
        public void Dispose()
        {
            foreach (var part in parts) part.Dispose();
        }
    }
}
