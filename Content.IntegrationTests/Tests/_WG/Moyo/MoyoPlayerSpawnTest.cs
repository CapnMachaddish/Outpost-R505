#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Genitals;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Server.Station.Systems;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.Moyo;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using NUnit.Framework;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// A Moyo spawned the way a player is, with a profile and a job, is not hurt by its own body. Playtest 2026-11-25: a
/// freshly joined Moyo took poison from the first second and went down inside a minute; the anatomy organ its
/// profile built carried no species, and the rejection took every organ without Moyo tissue for another species'.
/// </summary>
[TestFixture]
public sealed class MoyoPlayerSpawnTest : WolfmedGameTest
{
    [Test]
    public async Task ProfileSpawnedMoyoIsHealthyTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var spawning = server.System<StationSpawningSystem>();
        var body = server.System<SharedBodySystem>();
        var toxin = server.System<WolfmedToxinSystem>();

        EntityUid moyo = default;
        await server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.RandomWithSpecies("WGMoyo");
            moyo = spawning.SpawnPlayerMob(map.GridCoords, "Contractor", profile, station: null);
        });
        await Pair.RunSeconds(5);

        await server.WaitAssertion(() => AssertHealthy(moyo, body, toxin, "A fresh Moyo"));
    }

    /// <summary>
    /// The playtest character: a hundred-year-old Moyo with the Organic biotype, three traits and a breasts organ from
    /// its anatomy profile. The organ names no species and is the Moyo's own flesh.
    /// </summary>
    [Test]
    public async Task ProfileAnatomyIsNotForeignFleshTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var spawning = server.System<StationSpawningSystem>();
        var genitals = server.System<GenitalOrganSystem>();
        var body = server.System<SharedBodySystem>();
        var toxin = server.System<WolfmedToxinSystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        var anatomy = GenitalProfile.Empty.WithBreasts(new BreastsProfile("WGGenitalShapeBreastsPair", cup: 5));
        EntityUid moyo = default;
        await server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.RandomWithSpecies("WGMoyo")
                .WithAge(100)
                .WithSex(Sex.Female)
                .WithGender(Gender.Female)
                .WithBiotype(WGBiotype.Organic)
                .WithGenitals(anatomy)
                .WithTraitPreference("SelfAware", prototypes)
                .WithTraitPreference("Uncloneable", prototypes)
                .WithTraitPreference("Helmsmanship", prototypes);
            moyo = spawning.SpawnPlayerMob(map.GridCoords, "Contractor", profile, station: null);
        });
        await Pair.RunTicksSync(5);

        // Without a player session there is no consent master to build the organs at the spawn, so build them as it would.
        await server.WaitAssertion(() =>
        {
            genitals.BuildOrgans(moyo, anatomy);
            Assert.That(body.GetBodyOrgans(moyo).Any(o => o.Component.SlotId == "wg_genital_breasts"), "The anatomy organ was not built.");
        });
        await Pair.RunSeconds(5);

        await server.WaitAssertion(() => AssertHealthy(moyo, body, toxin, "A Moyo with its profile's anatomy"));
    }

    /// <summary>
    /// Another species' organ still poisons a Moyo: one that metabolises as a human, and one with no metabolism at all
    /// that was taken out of a human body.
    /// </summary>
    [Test]
    public async Task OtherFleshStillPoisonsAMoyoTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var body = server.System<SharedBodySystem>();
        var toxin = server.System<WolfmedToxinSystem>();

        EntityUid moyo = default, human = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        // A human liver, in a slot the Moyo never had.
        EntityUid liver = default;
        await server.WaitAssertion(() =>
        {
            var (torso, torsoPart) = body.GetBodyChildrenOfType(moyo, BodyPartType.Torso).First();
            Assert.That(body.TryCreateOrganSlot(torso, "liver", out _, torsoPart), "The fixture could not add a liver slot.");
            liver = SEntMan.SpawnAttachedTo("OrganHumanLiver", map.GridCoords);
            Assert.That(body.InsertOrgan(torso, liver, "liver", torsoPart), "The human liver would not go in.");
        });
        await Pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(toxin.GetLoad(moyo), Is.InRange(3f, 8f), $"The Moyo's toxin load is {toxin.GetLoad(moyo)}; a human liver should cost it two a second.");
                Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(moyo), "The Moyo is not marked as rejecting the liver.");
            });
            Assert.That(body.RemoveOrgan(liver), "The liver would not come out.");
            SEntMan.DeleteEntity(liver);
        });
        await Pair.RunSeconds(2);

        // Human eyes, which metabolise nothing, straight out of a human head.
        float before = 0f;
        await server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(moyo), Is.False, "The Moyo is still rejecting a liver it no longer has.");
            before = toxin.GetLoad(moyo);

            var moyoHead = body.GetBodyChildrenOfType(moyo, BodyPartType.Head).First().Id;
            var ownEyes = body.GetBodyOrgans(moyo).First(o => o.Component.SlotId == "eyes").Id;
            var humanEyes = body.GetBodyOrgans(human).First(o => o.Component.SlotId == "eyes").Id;
            Assert.That(body.RemoveOrgan(ownEyes), "The Moyo's eyes would not come out.");
            Assert.That(body.RemoveOrgan(humanEyes), "The human's eyes would not come out.");
            Assert.That(body.InsertOrgan(moyoHead, humanEyes, "eyes"), "The human eyes would not go in.");
        });
        await Pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(toxin.GetLoad(moyo) - before, Is.InRange(3f, 8f), $"The Moyo's toxin load rose by {toxin.GetLoad(moyo) - before}; human eyes should cost it two a second.");
                Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(moyo), "The Moyo is not marked as rejecting the eyes.");
            });
        });
    }

    /// <summary>No rejection, no toxin, no Poison, with the body listed on failure.</summary>
    private void AssertHealthy(EntityUid moyo, SharedBodySystem body, WolfmedToxinSystem toxin, string who)
    {
        var organs = body.GetBodyOrgans(moyo)
            .Select(o =>
            {
                var types = SEntMan.GetComponentOrNull<MetabolizerComponent>(o.Id)?.MetabolizerTypes;
                return $"{SEntMan.ToPrettyString(o.Id)} slot={o.Component.SlotId} tissue={SEntMan.HasComponent<WGMoyoTissueComponent>(o.Id)}" +
                       $" metabolizes={(types == null ? "-" : string.Join("/", types))} origin={o.Component.OriginalBody}";
            })
            .ToList();
        var parts = body.GetBodyChildren(moyo)
            .Select(p => $"{SEntMan.ToPrettyString(p.Id)} species={p.Component.Species} tissue={SEntMan.HasComponent<WGMoyoTissueComponent>(p.Id)}")
            .ToList();
        var damage = SEntMan.GetComponent<DamageableComponent>(moyo).Damage.DamageDict;
        var load = toxin.GetLoad(moyo);
        var listing = $"toxin {load:0.00} after five seconds ({load / 5f:0.00} a second net)\norgans:\n  " + string.Join("\n  ", organs) +
                      "\nparts:\n  " + string.Join("\n  ", parts) +
                      "\ndamage: " + string.Join(", ", damage.Where(kv => kv.Value > 0).Select(kv => $"{kv.Key}={kv.Value}"));
        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(moyo), Is.False, $"{who} rejects its own body.\n{listing}");
            Assert.That(load, Is.LessThan(0.5f), $"{who} carries toxin.\n{listing}");
            Assert.That(damage.GetValueOrDefault("Poison").Float(), Is.LessThan(0.5f), $"{who} takes Poison.\n{listing}");
        });
    }
}
