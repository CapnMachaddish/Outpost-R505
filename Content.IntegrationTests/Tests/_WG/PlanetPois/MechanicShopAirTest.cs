#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Components;
using Content.Server.Atmos.Piping.EntitySystems;
using Content.Server.Atmos.Piping.Unary.Components;
using Content.Server.Body.Components;
using Content.Server.NPC.HTN;
using Content.Server.Power.Generator;
using Content.Shared.Atmos;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Power.Generator;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.PlanetPois;

/// <summary>
/// The mechanic's garage is sealed, and its generator, the only power for its lights, exhausts carbon dioxide into the
/// room. The passive vent pair beside the generator trades the room's air with the outside, so the air stays safe for
/// the mechanic however long the generator runs.
/// </summary>
[TestFixture]
public sealed class MechanicShopAirTest
{
    private const string ShopPath = "/Maps/_WG/PlanetPois/mechanic_shop.yml";
    private const string Fuel = "WeldingFuel";
    private const int TankUnits = 300;

    /// <summary>Carbon dioxide on a tile at which a breath of it starts to poison (0.5u in the lungs, Reagents/gases.yml).</summary>
    private const float PoisonMoles = 0.5f / Atmospherics.BreathMolesToReagentMultiplier / Atmospherics.BreathPercentage;

    /// <summary>The shop floor and the vehicle bay that opens into it.</summary>
    private static readonly List<Vector2i> Room = Enumerable.Range(1, 13)
        .SelectMany(x => Enumerable.Range(1, 5).Select(y => new Vector2i(x, y)))
        .Concat(Enumerable.Range(6, 2).SelectMany(x => Enumerable.Range(-3, 4).Select(y => new Vector2i(x, y))))
        .ToList();

    /// <summary>
    /// With the vents, the generator runs fifteen minutes and the room's carbon dioxide levels off well under the poison
    /// level. Without them (the shop as it was), nearly all the exhaust stays in the room.
    /// </summary>
    [TestCase(true, 15)]
    [TestCase(false, 5)]
    public async Task GeneratorExhaustLeavesTheShop(bool vented, int minutes)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var atmos = server.System<AtmosphereSystem>();
        var maps = server.System<SharedMapSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();

        EntityUid map = default;
        MapId mapId = default;
        EntityUid grid = default;
        EntityUid generator = default;
        EntityUid mechanic = default;

        await server.WaitPost(() =>
        {
            map = maps.CreateMap(out mapId);
            var outside = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            outside.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            outside.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            atmos.SetMapAtmosphere(map, false, outside);

            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(mapId, new ResPath(ShopPath), out var loaded), Is.True);
            grid = loaded!.Value.Owner;
            entMan.EnsureComponent<GridAtmosphereComponent>(grid);
        });

        // Atmos gives the tiles their air mixtures.
        await server.WaitRunTicks(30);

        var exhaustRatio = 0f;
        DamageSpecifier baseline = default!;
        await server.WaitAssertion(() =>
        {
            // On a planet the shop's tiles take the world's air as they are laid; here every tile gets it by hand.
            var tiles = maps.GetAllTilesEnumerator(grid, entMan.GetComponent<MapGridComponent>(grid));
            while (tiles.MoveNext(out var tile))
            {
                if (atmos.GetTileMixture(grid, map, tile.Value.GridIndices, true) is not { Immutable: false } air)
                    continue;

                air.Clear();
                air.SetMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
                air.SetMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
                air.Temperature = Atmospherics.T20C;
            }

            // The shop's devices came up before its grid had an atmosphere to join; on a planet the merge joins them.
            var deviceSystem = server.System<AtmosDeviceSystem>();
            var devices = entMan.EntityQueryEnumerator<AtmosDeviceComponent, TransformComponent>();
            while (devices.MoveNext(out var uid, out var device, out var xform))
            {
                if (xform.GridUid == grid && device.JoinedGrid == null)
                    deviceSystem.RejoinAtmosphere((uid, device));
            }

            var vents = Owned<GasPassiveVentComponent>(entMan, grid);
            Assert.That(vents, Has.Count.EqualTo(2), "The shop should have a passive vent inside and one outside.");
            if (!vented)
            {
                foreach (var vent in vents)
                    entMan.DeleteEntity(vent);
            }

            generator = Owned<FuelGeneratorComponent>(entMan, grid).Single(uid => Proto(entMan, uid) == "PortableGeneratorJrPacman");
            mechanic = Owned<RespiratorComponent>(entMan, grid).Single(uid => Proto(entMan, uid) == "WGPoiMechanic");
            entMan.GetComponent<HTNComponent>(mechanic).Enabled = false;

            // What a player does to light the shop: wrench the generator down, fill it and start it.
            server.System<SharedTransformSystem>().AnchorEntity(generator);
            Assert.That(solutions.TryGetSolution(generator, "tank", out var tank, out _), Is.True);
            Assert.That(solutions.TryAddReagent(tank!.Value, Fuel, FixedPoint2.New(TankUnits), out var added), Is.True);
            Assert.That(added, Is.EqualTo(FixedPoint2.New(TankUnits)));
            server.System<GeneratorSystem>().SetFuelGeneratorOn(generator, true);
            Assert.That(entMan.GetComponent<FuelGeneratorComponent>(generator).On, Is.True, "The generator didn't start.");

            var exhaust = entMan.GetComponent<GeneratorExhaustGasComponent>(generator);
            Assert.That(exhaust.GasType, Is.EqualTo(Gas.CarbonDioxide));
            exhaustRatio = exhaust.MoleRatio;
            baseline = new DamageSpecifier(entMan.GetComponent<DamageableComponent>(mechanic).Damage);
        });

        // After five minutes of mixing, measure ten minutes of venting so a single burst doesn't dominate the result.
        const int settleMinutes = 5;
        var (startRoom, startExhaust, peak) = (0f, 0f, 0f);
        var peakTile = Vector2i.Zero;
        var (room, exhausted) = (0f, 0f);
        for (var minute = 1; minute <= minutes; minute++)
        {
            await server.WaitRunTicks(pair.SecondsToTicks(60f));
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.GetComponent<FuelGeneratorComponent>(generator).On, Is.True, "The generator stopped.");
                Assert.That(solutions.TryGetSolution(generator, "tank", out _, out var left), Is.True);
                exhausted = (TankUnits - left!.Volume.Float()) * exhaustRatio;

                room = 0f;
                foreach (var index in Room)
                {
                    if (atmos.GetTileMixture(grid, map, index) is not { } air)
                        continue;

                    var co2 = air.GetMoles(Gas.CarbonDioxide);
                    room += co2;
                    if (co2 > peak)
                        (peak, peakTile) = (co2, index);
                }
            });

            TestContext.Out.WriteLine($"{(vented ? "Vented" : "Sealed")}, minute {minute}: {exhausted:F1} mol exhausted, " +
                                      $"{room:F1} mol in the room, peak {peak:F2} mol at {peakTile} (poison at {PoisonMoles:F2}).");

            if (minute == settleMinutes)
                (startRoom, startExhaust) = (room, exhausted);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(exhausted, Is.GreaterThan(1f), "The generator exhausted nothing.");

            if (!vented)
            {
                // The cause: the room is sealed and keeps what the generator puts into it.
                Assert.That(room, Is.GreaterThan(exhausted * 0.9f),
                    $"Without its vents the shop should keep the exhaust: {room:F1} of {exhausted:F1} mol.");
                return;
            }

            Assert.That(peak, Is.LessThan(PoisonMoles * 0.5f),
                $"Carbon dioxide reached {peak:F2} mol at {peakTile}; a breath of it poisons from {PoisonMoles:F2}.");
            Assert.That(room - startRoom, Is.LessThan((exhausted - startExhaust) * 0.4f),
                $"The room's carbon dioxide kept climbing: {startRoom:F1} to {room:F1} mol while {exhausted - startExhaust:F1} mol was exhausted.");

            var damage = entMan.GetComponent<DamageableComponent>(mechanic).Damage;
            foreach (var type in new[] { "Poison", "Asphyxiation" })
            {
                Assert.That(damage.DamageDict.GetValueOrDefault(type).Float(), Is.LessThanOrEqualTo(baseline.DamageDict.GetValueOrDefault(type).Float()),
                    $"The mechanic took {type} damage.");
            }

            Assert.That(entMan.GetComponent<RespiratorComponent>(mechanic).SuffocationCycles, Is.Zero, "The mechanic is suffocating.");
        });

        await server.WaitPost(() => maps.DeleteMap(mapId));
        await pair.CleanReturnAsync();
    }

    private static string Proto(IEntityManager entMan, EntityUid uid) =>
        entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? string.Empty;

    /// <summary>The entities on a grid with a given component.</summary>
    private static List<EntityUid> Owned<T>(IEntityManager entMan, EntityUid grid) where T : IComponent
    {
        var result = new List<EntityUid>();
        var query = entMan.EntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                result.Add(uid);
        }

        return result;
    }
}
