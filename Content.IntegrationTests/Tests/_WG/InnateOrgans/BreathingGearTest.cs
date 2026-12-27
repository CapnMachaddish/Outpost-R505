#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.InnateOrgans;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Station.Systems;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.InnateOrgans;

/// <summary>What nitrogen and plasma breathers start with.</summary>
[TestFixture]
[TestOf(typeof(BreathingGearSystem))]
public sealed class BreathingGearTest
{
    private const string Nitrogen = "DoubleEmergencyNitrogenTankFilled";
    private const string Plasma = "WGDoubleEmergencyPlasmaTankFilled";

    /// <summary>They spawn with one double tank of their gas at hand, breathing from it in a room without air.</summary>
    [TestCase("Vox", null, "Contractor", Nitrogen)]
    [TestCase("SlimePerson", null, "Contractor", Nitrogen)]
    [TestCase("Human", "WGNitrogenLungs", "Contractor", Nitrogen)]
    [TestCase("Human", "WGPlasmaLungs", "Contractor", Plasma)]
    [TestCase("Vox", "WGPlasmaLungs", "Contractor", Plasma)]
    [TestCase("Human", "WGPlasmaLungs", "Prisoner", Plasma)]
    [TestCase("Human", "WGPlasmaLungs", null, Plasma)]
    [TestCase("Human", null, "Contractor", null)]
    public async Task StartsWithATankTest(string species, string? lungs, string? job, string? expected)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(species);
            if (lungs != null)
                profile = profile.WithInnateOrgans(new[] { new WGOrganPick(lungs, Content.Shared._WG.Augments.WGAugmentSlot.Chest) });

            var body = server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job, profile, null);
            var found = Carried(server.EntMan, body);
            Assert.That(found.Count(id => id == Nitrogen), Is.EqualTo(expected == Nitrogen ? 1 : 0), "One nitrogen tank, not two.");
            Assert.That(found.Count(id => id == Plasma), Is.EqualTo(expected == Plasma ? 1 : 0), "One plasma tank, not two.");
            if (expected == null)
                return;

            var tank = server.System<InventorySystem>().GetHandOrInventoryEntities(body)
                .Where(item => ent.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == expected)
                .ToList();
            Assert.That(tank, Has.Count.EqualTo(1), "It is at hand, not in a bag.");
            Assert.That(ent.GetComponent<InternalsComponent>(body).GasTankEntity, Is.Not.Null, "It is breathing from a tank.");
            Assert.That(server.System<RespiratorSystem>().CanMetabolizeInhaledAir(body), Is.True);
        });
        await server.WaitPost(() => server.EntMan.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    /// <summary>A synthetic body doesn't breathe, so it gets no tank.</summary>
    [Test]
    public async Task SyntheticGetsNoTankTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Vox").WithBiotype(WGBiotype.Synthetic);
            var body = server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, "Contractor", profile, null);
            Assert.That(Carried(server.EntMan, body), Has.No.Member(Nitrogen));
            server.EntMan.DeleteEntity(map.MapUid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A plasma breather lives on its tank, and breathes out no plasma.</summary>
    [Test]
    public async Task PlasmaIsUsedUpTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid body = default;
        EntityUid tank = default;
        var air = new GasMixture(1000) { Temperature = Atmospherics.T20C };
        var before = 0f;
        var left = 0f;
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithInnateOrgans(new[] { new WGOrganPick("WGPlasmaLungs", Content.Shared._WG.Augments.WGAugmentSlot.Chest) });
            body = server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, "Contractor", profile, null);
            tank = ent.GetComponent<InternalsComponent>(body).GasTankEntity!.Value;
            before = ent.GetComponent<GasTankComponent>(tank).Air.GetMoles(Gas.Plasma);
            air.SetMoles(Gas.Nitrogen, 40);
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
        });
        await pair.RunSeconds(20);
        await server.WaitAssertion(() =>
        {
            var ent = server.EntMan;
            var spent = before - ent.GetComponent<GasTankComponent>(tank).Air.GetMoles(Gas.Plasma);
            Assert.That(spent, Is.GreaterThan(0), "It breathes from the tank.");
            Assert.That(server.System<MobStateSystem>().IsAlive(body), Is.True);
            var damage = ent.GetComponent<DamageableComponent>(body).Damage.DamageDict;
            Assert.That(damage.GetValueOrDefault("Asphyxiation").Float(), Is.LessThan(1), "It doesn't suffocate.");
            Assert.That(damage.GetValueOrDefault("Poison").Float(), Is.LessThan(1), "Plasma doesn't poison it.");
        });

        // Every breath from here on shows what it leaves in the lungs just before it goes out again.
        var most = 0f;
        for (var i = 0; i < 300; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitPost(() =>
            {
                if (server.EntMan.GetComponent<RespiratorComponent>(body).Status != RespiratorStatus.Exhaling)
                    return;

                // An exhale empties the lungs into the air around.
                var lung = server.System<BodySystem>().GetBodyOrganEntityComps<LungComponent>((body, null)).Single();
                left = lung.Comp1.Air.GetMoles(Gas.Plasma);
                most = Math.Max(most, left);
            });
        }

        TestContext.Out.WriteLine($"plasma in the lungs: most {most}, last {left}");
        Assert.That(most, Is.GreaterThan(0));
        Assert.That(left, Is.LessThan(most / 20), "It would breathe plasma out.");
        await server.WaitPost(() => server.EntMan.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    /// <summary>Every role that issues a survival box has one for plasma lungs.</summary>
    [Test]
    public async Task EveryBoxGroupHasPlasmaTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            Assert.Multiple(() =>
            {
                foreach (var group in proto.EnumeratePrototypes<LoadoutGroupPrototype>())
                {
                    if (group.Loadouts.Any(id => id.Id != "LoadoutSpeciesVoxNitrogen" && Gated(id, "NitrogenBreatherNF")))
                        Assert.That(group.Loadouts.Any(id => Gated(id, "WGPlasmaBreather")), Is.True, $"{group.ID} has nothing for plasma lungs.");
                }
            });

            bool Gated(ProtoId<LoadoutPrototype> id, string breather)
            {
                var loadout = proto.Index(id);
                return loadout.Effects.Concat(loadout.HideEffects)
                    .OfType<Content.Shared.Preferences.Loadouts.Effects.GroupLoadoutEffect>()
                    .Any(effect => effect.Proto == breather);
            }
        });
        await pair.CleanReturnAsync();
    }

    private static List<string?> Carried(IEntityManager ent, EntityUid uid)
    {
        var found = new List<string?>();
        var left = new Stack<EntityUid>();
        left.Push(uid);
        while (left.TryPop(out var next))
        {
            var children = ent.GetComponent<TransformComponent>(next).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                found.Add(ent.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID);
                left.Push(child);
            }
        }

        return found;
    }
}
