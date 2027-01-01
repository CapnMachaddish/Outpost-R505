#nullable enable
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.RaceDwarf;
using Content.Server.Gatherable;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.RaceDwarf.DwarfTestFloor;

namespace Content.IntegrationTests.Tests._WG.RaceDwarf;

/// <summary>A dwarf's own pickaxe gets a quarter more out of a vein, and nobody and nothing else does.</summary>
[TestFixture]
[TestOf(typeof(WGHandMinerSystem))]
public sealed class DwarfHandMinerTest : WolfmedGameTest
{
    private const string Vein = "WGTestDwarfVein";
    private const string Ore = "GoldOre";

    [TestPrototypes]
    private const string Prototypes = @"
- type: ore
  id: WGTestDwarfOre
  oreEntity: GoldOre1
  minOreYield: 4
  maxOreYield: 4

- type: entity
  id: WGTestDwarfVein
  parent: AsteroidRock
  components:
  - type: OreVein
    oreChance: 1.0
    currentOre: WGTestDwarfOre
";

    [Test]
    public async Task OnlyTheDwarfsOwnHandGetsMore()
    {
        var map = await CreateTestMap();
        EntityUid dwarf = default, human = default, dwarfPick = default, humanPick = default, loosePick = default;

        await Server.WaitAssertion(() =>
        {
            Lay(SEntMan, map, -2, 6);
            dwarf = SEntMan.SpawnAtPosition("MobDwarf", At(map, 0));
            human = SEntMan.SpawnAtPosition("MobHuman", At(map, 0, 1));
            dwarfPick = SEntMan.SpawnAtPosition("Pickaxe", At(map, 0));
            humanPick = SEntMan.SpawnAtPosition("Pickaxe", At(map, 0, 1));
            loosePick = SEntMan.SpawnAtPosition("Pickaxe", At(map, -1));
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(dwarf, dwarfPick), Is.True);
            Assert.That(hands.TryPickupAnyHand(human, humanPick), Is.True);
        });

        Assert.That(await Strike(dwarf, dwarfPick), Is.EqualTo(5), "a dwarf's pickaxe got no more than usual.");
        Assert.That(await Strike(human, humanPick), Is.EqualTo(4), "a human beside a dwarf got more.");
        Assert.That(await Strike(dwarf, loosePick), Is.EqualTo(4), "a tool out of the dwarf's hands got more.");
        Assert.That(await Strike(dwarf, null), Is.EqualTo(4), "a rock broken by anything but a blow gave more.");

        await Server.WaitPost(() => SEntMan.EnsureComponent<ShuttleDeedComponent>(map.Grid.Owner));
        Assert.That(await Strike(dwarf, dwarfPick), Is.EqualTo(4), "rock on a ship gave more.");

        // The floor breaks in two under them. The piece without the deed is still a ship's.
        await Server.WaitPost(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            for (var y = -2; y <= 2; y++)
            {
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(3, y), Tile.Empty);
            }
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var pieces = 0;
            var grids = SEntMan.EntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (grids.MoveNext(out var grid, out _, out var xform))
            {
                if (xform.MapUid != map.MapUid || SEntMan.HasComponent<ShuttleDeedComponent>(grid))
                    continue;

                pieces++;
                Assert.That(SEntMan.HasComponent<WGShipPieceComponent>(grid), Is.True, "a piece of a ship passes for an asteroid.");
            }

            Assert.That(pieces, Is.GreaterThan(0), "Precondition: the floor didn't break.");
        });

        // Breaks a fresh vein and counts what lies there afterwards.
        async Task<int> Strike(EntityUid user, EntityUid? tool)
        {
            var before = 0;
            await Server.WaitPost(() =>
            {
                before = Units(SEntMan, Ore);
                var rock = SEntMan.SpawnAtPosition(Vein, At(map, 5));
                if (tool is not { } used)
                {
                    SEntMan.System<GatherableSystem>().Gather(rock, user);
                    return;
                }

                // Two blows in one tick break it once.
                SEntMan.EventBus.RaiseLocalEvent(rock, new AttackedEvent(used, user, At(map, 5)));
                SEntMan.EventBus.RaiseLocalEvent(rock, new AttackedEvent(used, user, At(map, 5)));
            });
            await RunTicksSync(3);

            var after = 0;
            await Server.WaitPost(() => after = Units(SEntMan, Ore));
            return after - before;
        }
    }

    [Test]
    public async Task SmallVeinsAreRolledFairly()
    {
        await Server.WaitAssertion(() =>
        {
            var miner = SEntMan.System<WGHandMinerSystem>();
            var total = 0;
            for (var i = 0; i < 8000; i++)
            {
                total += miner.RollExtra(2, 0.25f);
            }

            Assert.That(total / 8000f, Is.EqualTo(0.5f).Within(0.05f));
            Assert.That(miner.RollExtra(20, 0.25f), Is.EqualTo(5));
            Assert.That(miner.RollExtra(0, 0.25f), Is.Zero);
        });
    }
}
