#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Moyo;
using Content.Shared.Body.Organ;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// The sealed membrane: in vacuum a Moyo spends water and keeps its heat, radiates whatever heat it has over normal
/// so the void never overheats it, loses the seal once Parched and then cools; in air, or in a suit that holds
/// pressure, the membrane stays open and the water stays put.
/// </summary>
[TestFixture]
[TestOf(typeof(WGSealedMembraneSystem))]
public sealed class MoyoMembraneTest : WolfmedGameTest
{
    [Test]
    public async Task SealedMembraneSpendsWaterNotHeatTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateVacuumTestMap();
        var thirstSystem = server.System<ThirstSystem>();

        EntityUid moyo = default;
        var thirstBefore = 0f;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() => thirstBefore = SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst);

        await Pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            var membrane = SEntMan.GetComponent<WGSealedMembraneComponent>(moyo);
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            var temperature = SEntMan.GetComponent<TemperatureComponent>(moyo);
            var damage = SEntMan.GetComponent<DamageableComponent>(moyo).Damage.DamageDict;
            Assert.Multiple(() =>
            {
                Assert.That(membrane.Sealed, "The membrane did not seal in vacuum.");
                Assert.That(membrane.Hydrated, "The membrane counted a fresh Moyo as parched.");
                Assert.That(thirstBefore - thirst.CurrentThirst, Is.GreaterThan(5f),
                    $"Ten seconds of vacuum cost {thirstBefore - thirst.CurrentThirst} thirst; the membrane should spend about 1 a second.");
                Assert.That(temperature.CurrentTemperature, Is.GreaterThan(300f),
                    $"A sealed Moyo cooled to {temperature.CurrentTemperature} K in ten seconds of vacuum.");
                Assert.That(damage.GetValueOrDefault("Cold"), Is.EqualTo(FixedPoint2.Zero), "A sealed Moyo took cold damage.");
            });

            // Dry it out: the seal fails and the cold comes in.
            thirstSystem.SetThirst(moyo, thirst, thirst.ThirstThresholds[ThirstThreshold.Parched] - 10f);
        });

        await Pair.RunSeconds(15);
        await server.WaitAssertion(() =>
        {
            var membrane = SEntMan.GetComponent<WGSealedMembraneComponent>(moyo);
            var temperature = SEntMan.GetComponent<TemperatureComponent>(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(membrane.Hydrated, Is.False, "A parched Moyo still counted as hydrated.");
                Assert.That(temperature.CurrentTemperature, Is.LessThan(290f),
                    $"A parched Moyo held {temperature.CurrentTemperature} K after fifteen seconds of vacuum; the failing seal should let the cold in.");
            });
        });
    }

    /// <summary>
    /// The void never overheats a sealed Moyo. On a tile with next to no air (a breached room) the skin has nothing to
    /// exchange heat with and the regulator leaves its surplus in the body, which used to reach the vent's line inside
    /// half a minute and set the old vacuum exhaust off; the sealed membrane radiates that surplus, and a body brought
    /// outside hot from a suit cools within half a minute, for no water beyond the seal's own, with no cold bite and
    /// nothing from the vent.
    /// </summary>
    [Test]
    public async Task SealedMembraneRadiatesTheSurplusTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var atmosphere = server.System<AtmosphereSystem>();
        var bodyTemperature = server.System<WolfmedBodyTemperatureSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var temperature = server.System<TemperatureSystem>();

        // A walled tile whose own air is taken away: thin enough to seal the membrane, with no heat capacity to speak of.
        var centre = map.Tile.GridIndices;
        await server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<GridAtmosphereComponent>(map.Grid);
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0)
                        continue;

                    var indices = centre + new Vector2i(x, y);
                    mapSystem.SetTile(map.Grid, indices, map.Tile.Tile);
                    SEntMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid, indices.X + 0.5f, indices.Y + 0.5f));
                }
            }
        });
        await Pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            var air = atmosphere.GetTileMixture(map.Grid.Owner, map.MapUid, centre, true);
            Assert.That(air, Is.Not.Null, "The walled tile has no air mixture of its own.");
            Assert.That(air!.Immutable, Is.False, "The walled tile reads the map's immutable air.");
            air.Clear();
            Assert.That(air.TotalMoles, Is.LessThan(0.5f), "The tile's air did not go away.");
        });

        EntityUid moyo = default, hot = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            hot = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        var normal = 0f;
        var hotThirstBefore = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(atmosphere.GetContainingMixture(hot)?.TotalMoles ?? 0f, Is.LessThan(0.5f), "The Moyo are not standing in thin air.");
            normal = SEntMan.GetComponent<ThermalRegulatorComponent>(hot).NormalBodyTemperature;
            // One fresh out of a hardsuit: skin and core at 53 C.
            temperature.ForceChangeTemperature(hot, 326f);
            bodyTemperature.SetCore(hot, 326f);
            hotThirstBefore = SEntMan.GetComponent<ThirstComponent>(hot).CurrentThirst;
        });

        // Still well over the vent's line after five seconds, and the vent has nothing to say about it out here.
        await Pair.RunSeconds(5);
        await server.WaitAssertion(() =>
        {
            var hotSkin = SEntMan.GetComponent<TemperatureComponent>(hot).CurrentTemperature;
            Assert.That(hotSkin, Is.GreaterThan(normal + 1.5f), $"The hot Moyo cooled to {hotSkin} K inside five seconds; the radiator is too strong for the check.");
            Assert.That(VentExhausting(hot), Is.False, "The vent counted itself as exhausting in vacuum; it has nothing to shed into there.");
        });

        await Pair.RunSeconds(25);
        await server.WaitAssertion(() =>
        {
            var skin = SEntMan.GetComponent<TemperatureComponent>(moyo).CurrentTemperature;
            var hotSkin = SEntMan.GetComponent<TemperatureComponent>(hot).CurrentTemperature;
            var hotCore = bodyTemperature.GetCore(hot) ?? hotSkin;
            var spent = hotThirstBefore - SEntMan.GetComponent<ThirstComponent>(hot).CurrentThirst;
            var cold = SEntMan.GetComponent<DamageableComponent>(hot).Damage.DamageDict.GetValueOrDefault("Cold");

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<WGSealedMembraneComponent>(moyo).Sealed, "The membrane did not seal on the airless tile.");
                Assert.That(SEntMan.GetComponent<WGSealedMembraneComponent>(hot).Sealed, "The hot Moyo's membrane did not seal on the airless tile.");
                Assert.That(skin, Is.LessThan(normal + 1.5f),
                    $"A sealed Moyo at rest sits at {skin} K after half a minute on an airless tile; the membrane should radiate the regulator's surplus.");
                Assert.That(hotSkin, Is.LessThan(normal + 1.5f),
                    $"A Moyo brought outside at 326 K is still at {hotSkin} K after half a minute; the membrane should have radiated it down.");
                Assert.That(hotCore, Is.LessThan(normal + 3f),
                    $"Its core is still at {hotCore} K; the membrane should pull it down after the skin.");
                Assert.That(spent, Is.LessThan(45f),
                    $"Cooling off cost {spent} thirst in half a minute; the void should cost the seal's water and nothing more.");
                Assert.That(cold, Is.EqualTo(FixedPoint2.Zero), "Cooling off in the void bit the body with cold.");
                Assert.That(VentExhausting(hot), Is.False, "The vent still counts itself as exhausting.");
            });
        });
    }

    /// <summary>Whether the body's fitted vent counts itself as exhausting right now.</summary>
    private bool VentExhausting(EntityUid body)
    {
        var vents = SEntMan.EntityQueryEnumerator<WGMoyoVentComponent, OrganComponent>();
        while (vents.MoveNext(out _, out var vent, out var organ))
        {
            if (organ.Body == body && vent.Exhausting)
                return true;
        }

        return false;
    }

    [Test]
    public async Task MembraneStaysOpenInAirTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();

        EntityUid moyo = default;
        var thirstBefore = 0f;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() => thirstBefore = SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst);

        await Pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            var membrane = SEntMan.GetComponent<WGSealedMembraneComponent>(moyo);
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(membrane.Sealed, Is.False, "The membrane sealed in station air.");
                Assert.That(thirstBefore - thirst.CurrentThirst, Is.LessThan(2f),
                    $"Ten seconds in air cost {thirstBefore - thirst.CurrentThirst} thirst; only the normal decay should run.");
            });
        });
    }

    [Test]
    public async Task HardsuitKeepsMembraneOpenTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateVacuumTestMap();
        var inventory = server.System<InventorySystem>();

        EntityUid moyo = default, suit = default, helmet = default;
        var thirstBefore = 0f;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            suit = SEntMan.SpawnAttachedTo("ClothingOuterHardsuitBasic", map.GridCoords);
            helmet = SEntMan.SpawnAttachedTo("ClothingHeadHelmetHardsuitBasic", map.GridCoords);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryEquip(moyo, suit, "outerClothing", force: true), "Could not put the hardsuit on.");
            Assert.That(inventory.TryEquip(moyo, helmet, "head", force: true), "Could not put the helmet on.");
        });
        await Pair.RunTicksSync(5);
        await server.WaitAssertion(() => thirstBefore = SEntMan.GetComponent<ThirstComponent>(moyo).CurrentThirst);

        await Pair.RunSeconds(10);
        await server.WaitAssertion(() =>
        {
            var membrane = SEntMan.GetComponent<WGSealedMembraneComponent>(moyo);
            var thirst = SEntMan.GetComponent<ThirstComponent>(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(membrane.Sealed, Is.False, "The membrane sealed inside a hardsuit that holds pressure.");
                Assert.That(thirstBefore - thirst.CurrentThirst, Is.LessThan(2f),
                    $"Ten seconds in a hardsuit in vacuum cost {thirstBefore - thirst.CurrentThirst} thirst; the suit holds pressure, so the membrane should stay open.");
            });
        });
    }
}
