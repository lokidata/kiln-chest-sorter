using Kiln;
using Kiln.Testing;
using KilnChestSorter.Logic;
using Assert = Kiln.Testing.Assert;

namespace KilnChestSorter;

/// <summary>
/// Real moves between real chests, on a test server: <c>kiln test kiln-chest-sorter</c>. A spawned chest plays the player's
/// bag. Every test destroys its chests; never run them on a server with players.
/// </summary>
public sealed class InServerTests : IDisposable
{
    private const string Logs = "Material_T1_Wood_Logs";
    private const string Stone = "Material_T1_Stone_Flint";
    private const string ChestTemplate = "LootChest_Random_Cairn_Sarcophagus_Wood";

    private readonly List<EntityId> _spawned = [];
    private TimeSpan _now;

    public void Dispose()
    {
        if (!Capabilities.Is("spawn.destroy")) return;
        foreach (var chest in _spawned) Spawn.Destroy(chest);
    }

    [KilnTest(TimeoutSeconds = 60)]
    public async Task A_named_chest_takes_items_of_its_category_it_did_not_hold(TestContext t)
    {
        var (bag, named) = (await Chest(t), await Chest(t, "BOIS"));
        await Give(bag, Logs, 30);
        await Run(t, bag, station: false, named);
        Assert.Equal(30, Count(named, Logs));
        Assert.Equal(0, Count(bag, Logs));
    }

    [KilnTest(TimeoutSeconds = 60)]
    public async Task An_unnamed_chest_is_left_to_the_game(TestContext t)
    {
        var (bag, plain) = (await Chest(t), await Chest(t));
        await Give(bag, Logs, 30);
        await Run(t, bag, station: false, plain);
        Assert.Equal(30, Count(bag, Logs));
    }

    [KilnTest(TimeoutSeconds = 60)]
    public async Task A_station_keeps_logs_for_the_named_chest_and_lets_the_rest_go(TestContext t)
    {
        var (bag, plain, named) = (await Chest(t), await Chest(t), await Chest(t, "Bois"));
        await Give(bag, Logs, 30);
        await Give(bag, Stone, 20);
        await Give(plain, Logs, 1);
        await Give(plain, Stone, 1);
        await Run(t, bag, station: true, plain, named);
        Assert.Equal(30, Count(named, Logs));
        Assert.Equal(1, Count(plain, Logs));
        Assert.Equal(21, Count(plain, Stone));
    }

    [KilnTest(TimeoutSeconds = 60)]
    public async Task What_a_full_named_chest_refuses_goes_to_the_chest_that_holds_it(TestContext t)
    {
        var (bag, plain, full) = (await Chest(t), await Chest(t), await Chest(t, "Bois"));
        while (Items.Read(full)!.FreeSlots() > 0)
            Assert.Equal(ItemsStatus.Done, (await Items.Give(full, Id(Stone), 1, options: GiveOptions.NoMerge)).Status);
        await Give(bag, Logs, 30);
        await Give(plain, Logs, 1);
        var game = new KilnGame(t.Log);
        Assert.Equal(new Moved(0, IsFull: true), await game.Move(bag.Value, game.Bag(bag.Value).Single(), full.Value));   // what players are told
        await Run(t, bag, station: true, full, plain);
        Assert.Equal(0, Count(full, Logs));
        Assert.Equal(31, Count(plain, Logs));
    }

    // Kiln's rule on a real slot: what the game's own quick stack leaves, and what the sorter leaves.
    [KilnTest(TimeoutSeconds = 60)]
    public async Task A_locked_slot_keeps_its_items(TestContext t)
    {
        var (bag, plain, named) = (await Chest(t), await Chest(t), await Chest(t, "Bois"));
        await Give(bag, Logs, 30);
        await Give(plain, Logs, 1);
        await t.Ticks(3);
        var slot = Items.Read(bag)!.Slots.First(s => s.Item == Id(Logs)).Slot;
        using (new Locks.KilnLockGame(t.Log, (_, _) => true, _ => { }).Keep(slot.Value))
        {
            await Run(t, bag, station: true, [plain, named], null, slot.Value);
            Assert.Equal(30, Count(bag, Logs));
        }
        await Run(t, bag, station: true, plain, named);
        Assert.Equal(0, Count(bag, Logs));
    }

    [KilnTest(TimeoutSeconds = 60)]
    public async Task Gear_keeps_its_item_entity(TestContext t)
    {
        var sword = Items.All.First(i => i.IsGear && i.Name.Contains("Sword", StringComparison.OrdinalIgnoreCase));
        var (bag, named) = (await Chest(t), await Chest(t, "Armes"));
        Assert.Equal(ItemsStatus.Done, (await Items.Give(bag, sword.Id, 1)).Status);
        await t.Ticks(3);
        var before = Items.Read(bag)!.Slots.First(s => s.Item == sword.Id).ItemEntity;
        await Run(t, bag, station: false, named, sword.Name);
        Assert.Equal(before, Items.Read(named)!.Slots.First(s => s.Item == sword.Id).ItemEntity);
    }

    private Task Run(TestContext t, EntityId bag, bool station, params EntityId[] chests) => Run(t, bag, station, chests, null);

    private Task Run(TestContext t, EntityId bag, bool station, EntityId chest, string weapon) => Run(t, bag, station, [chest], weapon);

    // The sorter as the mod drives it: the interaction, the game's quick stack into each chest, then steps until it is done.
    private async Task Run(TestContext t, EntityId bag, bool station, EntityId[] chests, string? weapon, ulong locked = 0)
    {
        var file = """{"categories": {"Bois": {"items": ["LOGS"]}, "Armes": {"items": ["WEAPON"]}}}"""
            .Replace("LOGS", Logs).Replace("WEAPON", weapon ?? "123");
        var set = CategorySet.Read(file, [.. Items.All.Select(i => new ItemName(i.Id.Value, i.Name))]);
        var sorter = new Sorter(new KilnGame(t.Log), () => set, () => MessageLanguage.French, (_, slot) => slot == locked);
        if (station) sorter.StationUsed(bag.Value);
        foreach (var chest in chests) sorter.Transferred(bag.Value, chest.Value, (await Items.QuickStack(bag, chest)).Done);
        sorter.Step(_now += TimeSpan.FromSeconds(0.1));
        await t.Ticks(60);
        sorter.Stop();
    }

    private async Task<EntityId> Chest(TestContext t, string? name = null)
    {
        var bases = World.Find("BaseIdComponent");
        var near = bases.Count > 0 && World.Position(bases[0]) is { } p ? p : new WorldPosition(3806, 834, 1434);
        var chest = await Spawn.Entity(ChestTemplate, near with { X = near.X + 6 + 2 * _spawned.Count });
        _spawned.Add(chest);
        await t.Until(() => Items.Read(chest) is { Initialized: true }, TimeSpan.FromSeconds(10), "the chest to be ready");
        await t.Ticks(30);
        foreach (var slot in Items.Read(chest)!.Slots.Where(s => !s.IsEmpty))
            Assert.Equal(ItemsStatus.Done, (await Items.TakeSlot(chest, slot)).Status);
        if (name != null) Assert.True(await Items.SetContainerName(chest, name), "the chest takes the name");
        return chest;
    }

    private static ItemId Id(string name) => Items.Lookup(name)!.Id;

    private static int Count(EntityId chest, string item) => Items.Read(chest)!.Count(Id(item));

    private static async Task Give(EntityId chest, string item, int count) =>
        Assert.Equal(ItemsStatus.Done, (await Items.Give(chest, Id(item), count)).Status);
}
