#pragma warning disable KILN121   // Finder asks for the capability
using Kiln;
using KilnChestSorter.Logic;

namespace KilnChestSorter.Find;

/// <summary>The chests the player's game has loaded. The game's main thread only.</summary>
internal static class ClientChests
{
    /// <summary>Every container with a place in the world.</summary>
    /// <param name="player">Where the player is.</param>
    public static IReadOnlyList<NearbyChest> Around(WorldPosition player)
    {
        var chests = new List<NearbyChest>();
        foreach (var entity in ClientItems.FindInventories(InventoryKinds.Containers))
        {
            if (ClientItems.Position(entity) is not { } position) continue;
            var items = (ClientItems.Read(entity)?.Slots ?? []).Where(s => !s.IsEmpty).Select(s => s.Item.Value).ToHashSet();
            chests.Add(new NearbyChest(entity.Value, ClientItems.ContainerName(entity), position.DistanceTo(player), items));
        }
        return chests;
    }
}
