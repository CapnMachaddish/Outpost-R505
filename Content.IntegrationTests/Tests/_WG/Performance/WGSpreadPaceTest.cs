#nullable enable
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Spreader;
using Content.Shared._ES.TileFires;
using Content.Shared.Atmos;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A tile fire gets its turn to spread once a second, and one that slept gets it back when a tile comes free.</summary>
[TestFixture]
[TestOf(typeof(SpreaderSystem))]
public sealed class WGSpreadPaceTest
{
    private const int Seconds = 20;

    /// <summary>The first fire and one more for every second, which is all the fire spreader's updatesPerSecond of 1 allows.</summary>
    private const int Tiles = Seconds + 1;

    // A tile fire with the chance taken out: it always spreads, never tires and leaves the air as it is.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGSpreadPaceFire
  parent: ESTileFire
  components:
  - type: ESTileFire
    prototype: WGSpreadPaceFire
    baseSpreadChance: 1
    minFirestacksToSpread: 1
    firestacksRemoveOnSpread: 0
  - type: Flammable
    firestackFade: 0
    fireStacks: 5
    fireEnergyMultiplier: 0
    smokeMolsReleasedPerStack: 0
    oxygenMolsBurntPerStack: 0
";

    [Test]
    public async Task AFireTakesATileASecond()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var atmos = server.System<AtmosphereSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;

        await server.WaitPost(() =>
        {
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            Fill(air);
            atmos.SetMapAtmosphere(map.MapUid, false, air);
            for (var x = 0; x < Tiles; x++)
                server.System<SharedMapSystem>().SetTile(grid, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);

            entMan.EnsureComponent<GridAtmosphereComponent>(grid);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(2));
        await server.WaitAssertion(() =>
        {
            for (var x = 0; x < Tiles; x++)
            {
                var air = atmos.GetTileMixture(grid, map.MapUid, new Vector2i(x, 0));
                Assert.That(air, Is.Not.Null, $"Tile {x} has no air.");
                Fill(air!);
            }

            entMan.SpawnAttachedTo("WGSpreadPaceFire", new EntityCoordinates(grid, 0.5f, 0.5f));
            Assert.That(entMan.GetComponent<SpreaderGridComponent>(grid).SpreadQueues["ESTileFire"], Has.Count.EqualTo(1), "A new fire is not queued.");
        });

        // Half a second over each time, so no count hangs on the very tick of a turn.
        var tick = server.Timing.TickRate;
        await server.WaitRunTicks(tick * Seconds / 2 + tick / 2);
        await server.WaitAssertion(() => Assert.That(Burning(), Is.EqualTo(Seconds / 2 + 1), "The fire spread at another pace."));
        await server.WaitRunTicks(tick * Seconds / 2);
        await server.WaitAssertion(() => Assert.That(Burning(), Is.EqualTo(Tiles), "The fire covers another area than it did."));

        // By now every fire has found no free tile and gone to sleep.
        await server.WaitRunTicks(tick * 2);
        await server.WaitAssertion(() =>
        {
            var active = entMan.EntityQueryEnumerator<ESTileFireComponent, ActiveEdgeSpreaderComponent>();
            Assert.That(active.MoveNext(out _, out _), Is.False, "A fire with nowhere to go is still trying.");
            var query = entMan.EntityQueryEnumerator<ESTileFireComponent, TransformComponent>();
            var gone = EntityUid.Invalid;
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == grid && (int) xform.LocalPosition.X == 5)
                    gone = uid;
            }

            entMan.DeleteEntity(gone);
            Assert.That(Burning(), Is.EqualTo(Tiles - 1));
        });

        await server.WaitRunTicks(tick * 3 / 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Burning(), Is.EqualTo(Tiles), "The fires beside a freed tile did not wake and take it.");
            entMan.DeleteEntity(grid);
        });

        await pair.CleanReturnAsync();
        return;

        static void Fill(GasMixture air)
        {
            air.SetMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.SetMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            air.Temperature = Atmospherics.T20C;
        }

        int Burning()
        {
            var count = 0;
            var query = entMan.EntityQueryEnumerator<ESTileFireComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                if (xform.GridUid == grid)
                    count++;
            }

            return count;
        }
    }
}
