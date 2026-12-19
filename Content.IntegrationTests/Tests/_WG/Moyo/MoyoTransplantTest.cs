#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._Shitmed.DelayedDeath;
using Content.Server._WG.Moyo;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Administration.Systems;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Mobs.Systems;
using NUnit.Framework;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// Moyo tissue in and out of bodies. The playtest of 2026-11-24: a deep-core put into a body the surgeon had emptied
/// left the paddles refusing ("required vital organs are not present") and a rejuvenate doing nothing, so a fresh
/// brain has to count as the brain it is. The organ art follows the life of the body an organ sits in. Moyo tissue in
/// a body without deep-blue is rejected, and a Moyo rejects another species' flesh the same way; bio-synthetic tissue
/// adapts to any host and is spared.
/// </summary>
[TestFixture]
public sealed class MoyoTransplantTest : WolfmedGameTest
{
    [Test]
    public async Task FreshDeepCoreRevivesAndIsRejectedTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var body = server.System<SharedBodySystem>();
        var life = server.System<WolfmedLifeSystem>();
        var mobState = server.System<MobStateSystem>();
        var revival = server.System<WolfmedRevivalSystem>();
        var toxin = server.System<WolfmedToxinSystem>();

        EntityUid moyo = default, human = default;
        await server.WaitPost(() =>
        {
            moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords);
            human = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
        });
        await Pair.RunTicksSync(5);

        revival.ForcedRoll = 0f;
        try
        {
            await server.WaitAssertion(() =>
            {
                foreach (var (patient, label) in new[] { (moyo, "Moyo"), (human, "human") })
                {
                    var old = life.GetBrainOrgan(patient);
                    Assert.That(old, Is.Not.Null, $"{label}: no brain organ to take out.");
                    Assert.That(body.RemoveOrgan(old!.Value.Owner), $"{label}: the brain could not be removed.");
                    Assert.Multiple(() =>
                    {
                        Assert.That(mobState.IsDead(patient), $"{label}: lived without a brain.");
                        Assert.That(SEntMan.HasComponent<DebrainedComponent>(patient), $"{label}: not marked debrained.");
                        Assert.That(SEntMan.HasComponent<DelayedDeathComponent>(patient), $"{label}: a debrained body should carry the paddles' refusal.");
                    });

                    // A deep-core fresh off the shelf, never in a body, into the head.
                    var core = SEntMan.SpawnAttachedTo("WGOrganMoyoDeepCore", map.GridCoords);
                    var head = body.GetBodyChildrenOfType(patient, BodyPartType.Head).First().Id;
                    Assert.That(body.InsertOrgan(head, core, "brain"), $"{label}: the deep-core would not go in.");
                    Assert.Multiple(() =>
                    {
                        Assert.That(SEntMan.HasComponent<DebrainedComponent>(patient), Is.False, $"{label}: still debrained with a deep-core in the head.");
                        Assert.That(SEntMan.HasComponent<DelayedDeathComponent>(patient), Is.False, $"{label}: the paddles would still refuse a body with a brain.");
                        Assert.That(mobState.IsDead(patient), $"{label}: a transplant alone should not restart the body.");
                    });

                    Assert.That(revival.TryDefibrillate(patient, out var line), $"{label}: the shock was refused: {line}.");
                }
            });

            await Pair.RunSeconds(3);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(mobState.IsDead(moyo), Is.False, "The Moyo died again after the shock.");
                    Assert.That(mobState.IsDead(human), Is.False, "The human died again after the shock.");
                    // The Moyo's own kind of tissue costs it nothing; the human is rejecting the core at two a second.
                    Assert.That(toxin.GetLoad(moyo), Is.EqualTo(0f).Within(0.01f), "A Moyo rejected its own deep-core.");
                    Assert.That(toxin.GetLoad(human), Is.InRange(3f, 8f), $"The human's toxin load is {toxin.GetLoad(human)}; a deep-core should cost it two a second.");
                    Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(human), "The human is not marked as rejecting the core.");
                    Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(moyo), Is.False, "The Moyo is marked as rejecting its own core.");
                });
            });
        }
        finally
        {
            revival.ForcedRoll = null;
        }
    }

    [Test]
    public async Task MoyoRejectsHumanArmTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var body = server.System<SharedBodySystem>();
        var wolfmedBody = server.System<WolfmedBodySystem>();
        var toxin = server.System<WolfmedToxinSystem>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var arm = body.GetBodyChildrenOfType(moyo, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First().Id;
            var torso = body.GetBodyChildrenOfType(moyo, BodyPartType.Torso).First().Id;
            Assert.That(wolfmedBody.TryDetachPart(arm), "The Moyo's arm would not come off.");
            var human = SEntMan.SpawnAttachedTo("LeftArmHuman", map.GridCoords);
            Assert.That(body.AttachPart(torso, "left arm", human), "The human arm would not go on.");
        });

        await Pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(toxin.GetLoad(moyo), Is.InRange(1.5f, 4f), $"The Moyo's toxin load is {toxin.GetLoad(moyo)}; a human arm should cost it one a second.");
                Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(moyo), "The Moyo is not marked as rejecting the arm.");
            });

            // Off again: the rejection ends with the next second.
            var arm = body.GetBodyChildrenOfType(moyo, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First().Id;
            Assert.That(wolfmedBody.TryDetachPart(arm), "The human arm would not come off again.");
        });

        await Pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(moyo), Is.False, "The Moyo is still rejecting an arm it no longer has.");
        });
    }

    /// <summary>
    /// Bio-synthetic tissue adapts to any host, a Moyo's included (playtest 2026-11-25: a bio-synthetic limb sewn on
    /// poisoned the Moyo as a human one does). The Shitmed bio-synthetic parts and organs all carry the marker; the
    /// Avali module's own synth limbs are an Avali shape and are left alone. A bio-synthetic arm costs the Moyo no
    /// toxin and starts no rejection.
    /// </summary>
    [Test]
    public async Task BioSyntheticLimbIsNotRejectedTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var body = server.System<SharedBodySystem>();
        var wolfmedBody = server.System<WolfmedBodySystem>();
        var toxin = server.System<WolfmedToxinSystem>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            foreach (var id in new[]
                     {
                         "BioSynthHeadEmpty", "BioSynthLeftArm", "BioSynthRightArm", "BioSynthLeftHand", "BioSynthRightHand",
                         "BioSynthLeftLeg", "BioSynthRightLeg", "BioSynthLeftFoot", "BioSynthRightFoot",
                         "BioSynthHeart", "BioSynthLiver", "BioSynthLungs", "BioSynthEyes",
                         "WGBioSynthKidneys", "WGBioSynthStomach",
                     })
            {
                var piece = SEntMan.SpawnAttachedTo(id, map.GridCoords);
                Assert.That(SEntMan.HasComponent<WolfmedBioSyntheticComponent>(piece), $"{id} is not marked bio-synthetic.");
                SEntMan.DeleteEntity(piece);
            }

            var arm = body.GetBodyChildrenOfType(moyo, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).First().Id;
            var torso = body.GetBodyChildrenOfType(moyo, BodyPartType.Torso).First().Id;
            Assert.That(wolfmedBody.TryDetachPart(arm), "The Moyo's arm would not come off.");
            var synthetic = SEntMan.SpawnAttachedTo("BioSynthLeftArm", map.GridCoords);
            Assert.That(body.AttachPart(torso, "left arm", synthetic), "The bio-synthetic arm would not go on.");
        });

        await Pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(toxin.GetLoad(moyo), Is.LessThan(0.5f), $"A bio-synthetic arm cost the Moyo {toxin.GetLoad(moyo)} toxin; it adapts to any host.");
                Assert.That(SEntMan.HasComponent<WGMoyoRejectionComponent>(moyo), Is.False, "The Moyo is rejecting a bio-synthetic arm.");
            });
        });
    }

    [Test]
    public async Task OrganArtFollowsLifeTest()
    {
        var server = Pair.Server;
        await server.WaitIdleAsync();
        var map = await CreateTestMap();
        var appearance = server.System<AppearanceSystem>();
        var body = server.System<SharedBodySystem>();
        var life = server.System<WolfmedLifeSystem>();
        var mobState = server.System<MobStateSystem>();
        var rejuvenate = server.System<RejuvenateSystem>();

        EntityUid moyo = default;
        await server.WaitPost(() => moyo = SEntMan.SpawnAttachedTo("WGMobMoyo", map.GridCoords));
        await Pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var core = life.GetBrainOrgan(moyo)!.Value.Owner;
            var heart = body.GetBodyOrganEntityComps<WGMoyoMacrochondriaComponent>(moyo).Single().Owner;
            Assert.Multiple(() =>
            {
                Assert.That(Alive(core), "The deep-core of a living Moyo reads inert.");
                Assert.That(Alive(heart), "The macrochondria of a living Moyo reads inert.");
                Assert.That(SEntMan.GetComponent<PointLightComponent>(heart).Enabled, "The macrochondria of a living Moyo gives no light.");
            });

            // Out of the body: inert at once, and the body it left dies without its brain, with everything in it.
            Assert.That(body.RemoveOrgan(core), "The deep-core could not be removed.");
            Assert.Multiple(() =>
            {
                Assert.That(mobState.IsDead(moyo), "A Moyo lived without its deep-core.");
                Assert.That(Alive(core), Is.False, "A deep-core on the floor still glows.");
                Assert.That(Alive(heart), Is.False, "The macrochondria of a dead Moyo still glows.");
                Assert.That(SEntMan.GetComponent<PointLightComponent>(heart).Enabled, Is.False, "The macrochondria of a dead Moyo still gives light.");
            });

            // One off the shelf starts inert.
            var spare = SEntMan.SpawnAttachedTo("WGOrganMoyoDeepCore", map.GridCoords);
            Assert.That(Alive(spare), Is.False, "A deep-core spawned loose glows.");

            // Back in, still in a dead body; then brought back, and alight again.
            var head = body.GetBodyChildrenOfType(moyo, BodyPartType.Head).First().Id;
            Assert.That(body.InsertOrgan(head, core, "brain"), "The deep-core would not go back in.");
            Assert.That(Alive(core), Is.False, "A deep-core in a dead body glows.");
            rejuvenate.PerformRejuvenate(moyo);
            Assert.Multiple(() =>
            {
                Assert.That(mobState.IsDead(moyo), Is.False, "A rejuvenate left the Moyo dead.");
                Assert.That(Alive(core), "The deep-core of a rejuvenated Moyo reads inert.");
                Assert.That(Alive(heart), "The macrochondria of a rejuvenated Moyo reads inert.");
                Assert.That(SEntMan.GetComponent<PointLightComponent>(heart).Enabled, "The macrochondria of a rejuvenated Moyo gives no light.");
            });
        });

        bool Alive(EntityUid organ) => appearance.TryGetData<bool>(organ, WGMoyoOrganVisuals.Alive, out var alive) && alive;
    }
}
