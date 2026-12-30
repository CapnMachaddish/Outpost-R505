using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Lattice;
using Content.Server.Power.Components;
using Content.Shared._WG.Lattice;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Lattice;

/// <summary>
/// The Coda survey fittings work while powered and anchored: the surge bus holds power, nothing boards in a watch
/// lamp's light, the survey array clears the ship's scopes, the scrubber bleeds soaked-in Drift off, and the two
/// stabilisers shelter by their own shares.
/// </summary>
public sealed class WGCodaGearTest
{
    [Test]
    public async Task FittingsRunWhilePoweredAndAnchored()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var transform = entities.System<SharedTransformSystem>();
        var maps = entities.System<SharedMapSystem>();
        var gear = entities.System<WGCodaGearSystem>();
        var hazards = entities.System<WGCodaHazardSystem>();
        var grid = map.Grid.Owner;
        var fitted = new List<EntityUid>();
        EntityUid lamp = default;

        EntityUid Fit(string proto, Vector2 offset)
        {
            var uid = entities.SpawnAttachedTo(proto, map.GridCoords.Offset(offset));
            if (!entities.GetComponent<TransformComponent>(uid).Anchored)
                transform.AnchorEntity(uid);
            entities.GetComponent<ApcPowerReceiverComponent>(uid).NeedsPower = false;
            fitted.Add(uid);
            return uid;
        }

        await server.WaitAssertion(() =>
        {
            var gridComp = entities.GetComponent<MapGridComponent>(grid);
            var floor = maps.GetTileRef(grid, gridComp, new Vector2i(0, 0)).Tile;
            for (var x = -12; x <= 12; x++)
            {
                maps.SetTile(grid, gridComp, new Vector2i(x, 0), floor);
            }

            lamp = Fit("WGAsfWatchLamp", Vector2.Zero);
            Fit("WGAsfSurgeBus", new Vector2(1f, 0f));
            Fit("WGAsfHullScrubber", new Vector2(2f, 0f));
            Fit("WGAsfSurveyArray", new Vector2(3f, 0f));
        });

        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            gear.Refresh();
            Assert.That(gear.HoldsPower(grid), Is.True, "the surge bus isn't holding the power.");
            Assert.That(gear.ScrubRate(grid), Is.GreaterThan(0f), "the scrubber isn't running.");
            Assert.That(entities.HasComponent<WGSurveyScopeComponent>(grid), Is.True, "the survey array didn't clear the ship's scopes.");
            Assert.That(gear.Alarm(grid), Is.True, "the watch lamp didn't sound.");

            var range = entities.GetComponent<WGCodaWatchLampComponent>(lamp).Range;
            var lampAt = entities.GetComponent<TransformComponent>(lamp).Coordinates;
            Assert.That(gear.Watched(grid, lampAt.Offset(new Vector2(range - 1f, 0f))), Is.True);
            Assert.That(gear.Watched(grid, lampAt.Offset(new Vector2(range + 2f, 0f))), Is.False);

            // Nothing is ever put aboard inside the lamp's light.
            var gridEnt = (grid, entities.GetComponent<MapGridComponent>(grid));
            var found = 0;
            for (var i = 0; i < 40; i++)
            {
                if (!hazards.TryFindQuietFloor(gridEnt, new List<EntityUid>(), out var at))
                    continue;

                found++;
                Assert.That(transform.InRange(lampAt, at, range), Is.False, $"a boarding spot at {at.Position} is in the lamp's light.");
            }

            Assert.That(found, Is.GreaterThan(0), "no boarding spot was found outside the lamp's light.");

            foreach (var uid in fitted)
            {
                entities.DeleteEntity(uid);
            }

            gear.Refresh();
            Assert.That(gear.HoldsPower(grid), Is.False);
            Assert.That(gear.ScrubRate(grid), Is.Zero);
            Assert.That(gear.Watched(grid, lampAt), Is.False);
            Assert.That(entities.HasComponent<WGSurveyScopeComponent>(grid), Is.False, "the scopes stayed clear without the array.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BluespaceStabiliserSheltersLessThanExotic()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var transform = entities.System<SharedTransformSystem>();

        EntityUid Fit(string proto)
        {
            var uid = entities.SpawnAttachedTo(proto, map.GridCoords);
            if (!entities.GetComponent<TransformComponent>(uid).Anchored)
                transform.AnchorEntity(uid);
            entities.GetComponent<ApcPowerReceiverComponent>(uid).NeedsPower = false;
            return uid;
        }

        await server.WaitAssertion(() => Fit("WGAsfLatticeStabiliser"));
        await pair.RunSeconds(3f);
        var bluespace = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.TryGetComponent<WGLatticeShelterComponent>(map.Grid, out var shelter), Is.True, "the lantern-pattern stabiliser didn't shelter its grid.");
            bluespace = shelter!.Shelter;
            Assert.That(shelter.StopsTaking, Is.True);
            Assert.That(bluespace, Is.GreaterThan(0f).And.LessThan(1f));
            Fit("WGLatticeStabiliser");
        });

        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<WGLatticeShelterComponent>(map.Grid).Shelter, Is.EqualTo(1f),
                "the exotic matter stabiliser doesn't keep all the Drift off.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Out of the Coda, a scrubber bleeds off what a hull soaked in, with nobody aboard.</summary>
    [Test]
    public async Task ScrubberBleedsResidueWithNobodyAboard()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.ResolveDependency<IEntityManager>();
        var transform = entities.System<SharedTransformSystem>();
        var gear = entities.System<WGCodaGearSystem>();

        await server.WaitAssertion(() =>
        {
            var scrubber = entities.SpawnAttachedTo("WGAsfHullScrubber", map.GridCoords);
            if (!entities.GetComponent<TransformComponent>(scrubber).Anchored)
                transform.AnchorEntity(scrubber);
            entities.GetComponent<ApcPowerReceiverComponent>(scrubber).NeedsPower = false;
            entities.EnsureComponent<WGDriftComponent>(map.Grid).Residue = 5f;
        });

        await pair.RunSeconds(3f);
        await server.WaitAssertion(() =>
        {
            gear.Refresh();
            gear.Scrub(60f);
            var drift = entities.GetComponent<WGDriftComponent>(map.Grid);
            Assert.That(drift.Residue, Is.LessThan(5f), $"the scrubber cleared nothing (rate {gear.ScrubRate(map.Grid)}).");

            // In the Coda it soaks nothing off.
            entities.System<WGLatticeSystem>().Setup(map.MapUid);
            transform.SetWorldPosition(map.Grid.Owner, new Vector2(72000f, 0f));
            var before = drift.Residue;
            gear.Scrub(60f);
            Assert.That(drift.Residue, Is.EqualTo(before), "the scrubber ran in the Coda.");
        });

        await pair.CleanReturnAsync();
    }
}
