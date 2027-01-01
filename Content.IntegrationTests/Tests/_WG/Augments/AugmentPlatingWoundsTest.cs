#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Wolfmed.Hud;
using Content.Server._WG.Wolfmed.Wounds;
using Content.Shared._Onyx.Body.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Medical.Surgery.Conditions;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Augments;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Sounds;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Augments;

/// <summary>A plated chest takes a machine's wounds and fractures, and the person in it stays flesh.</summary>
[TestFixture]
[TestOf(typeof(WolfmedPlatedPartComponent))]
public sealed class AugmentPlatingWoundsTest : WolfmedGameTest
{
    [TestCase("Human")]
    [TestCase("Diona")]
    public async Task PlatedChestTakesMechanicalWounds(string species)
    {
        await OverrideCVar(Side.Server, WolfmedCVars.WoundLadders, false);
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("Mob" + species, map.GridCoords);
            var torso = Torso(body);
            Plate(body, species);
            Assert.That(Torso(body), Is.EqualTo(torso), "The torso itself was replaced.");

            Hit(body, "Slash", 20);
            Assert.That(Wounds(torso), Does.Contain("CyberneticMechanicalDamageWound"));
            Hit(body, "Blunt", 75);

            var traits = SEntMan.System<WolfmedWoundTraitSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(Wounds(torso), Does.Contain("CyberneticFrameFractureWound"));
                Assert.That(Wounds(torso).Intersect(new[] { "SlashWound", "BluntWound", "BoneFractureWound", "PlantSlashWound", "PlantBluntWound" }), Is.Empty);
                Assert.That(SEntMan.HasComponent<PainComponent>(torso), Is.False, "The frame feels pain.");
                Assert.That(traits.IsMechanical(torso), Is.True, "A welder has nothing to repair.");
                Assert.That(traits.IsMechanical(Part(body, BodyPartType.Head)), Is.False, "The head was converted too.");
            });
        });
    }

    /// <summary>The torso stands for the whole body in several places, which must not take a plated person for a machine.</summary>
    [Test]
    public async Task PersonStaysFlesh()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Plate(body, "Human");
            var torso = Torso(body);
            var heart = SEntMan.System<SharedBodySystem>().GetPartOrgans(torso).Single(o => o.Component.SlotId == "heart").Id;
            SEntMan.System<OrganHealthSystem>().ChangeHealth((heart, SEntMan.GetComponent<WolfmedOrganComponent>(heart)), -5);

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.System<WolfmedSyntheticHudSystem>().IsMechanicalBody(body), Is.False, "sees a synthetic's HUD");
                Assert.That(SEntMan.System<WolfmedOrganicSoundSystem>().IsOrganicBody(body), Is.True, "sounds like a machine");
                Assert.That(Lists("WGSurgeryHealHeart", body, torso), Is.True, "a flesh heart behind plating can't be healed");
                Assert.That(Lists("WGSurgeryRepairSynthPump", body, torso), Is.False, "a flesh heart is offered a pump repair");
            });
        });
    }

    /// <summary>Plating is opened by the same hits as a living chest, and leaves the organs in.</summary>
    [Test]
    public async Task PlatingCanBeBreached()
    {
        await OverrideCVar(Side.Server, WolfmedCVars.WoundLadders, false);
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var thresholds = SEntMan.System<MobThresholdSystem>();
            thresholds.SetMobStateThreshold(body, FixedPoint2.New(4000), MobState.Critical);
            thresholds.SetMobStateThreshold(body, FixedPoint2.New(5000), MobState.Dead);
            Plate(body, "Human");
            var torso = Torso(body);
            var organs = SEntMan.System<SharedBodySystem>().GetPartOrgans(torso).Count();

            Hit(body, "Slash", 200);
            Hit(body, "Slash", 50);
            Assert.That(Wounds(torso), Does.Contain("WGWolfmedChassisBreachWound"));
            Assert.That(SEntMan.System<SharedBodySystem>().GetPartOrgans(torso).Count(), Is.EqualTo(organs));
        });
    }

    /// <summary>A chassis that is plated stays the chassis it was.</summary>
    [Test]
    public async Task ChassisIsLeftAlone()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobIPC", map.GridCoords);
            Plate(body, "IPC");
            var torso = Torso(body);
            Assert.That(SEntMan.GetComponent<WoundableComponent>(torso).Profile.Id, Is.EqualTo("IpcBodyPartProfile"));
            Assert.That(SEntMan.System<WolfmedSyntheticHudSystem>().IsMechanicalBody(body), Is.True);
        });
    }

    private void Plate(EntityUid body, string species)
    {
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species).WithAugments(new Dictionary<WGAugmentPlace, WGAugmentChoice>
        {
            [WGAugmentSlot.Chest] = new("WGAugmentCyberChest", "WGAugmentStyleNatural"),
        });
        var ev = new WGApplyAugmentsEvent(profile);
        SEntMan.EventBus.RaiseLocalEvent(body, ref ev);
    }

    private void Hit(EntityUid body, string type, int amount)
    {
        var damage = new DamageSpecifier { DamageDict = { [new ProtoId<DamageTypePrototype>(type)] = FixedPoint2.New(amount) } };
        SEntMan.System<DamageableSystem>().TryChangeDamage(body, damage, ignoreResistances: true, origin: body, targetPart: TargetBodyPart.Torso);
    }

    private bool Lists(string surgery, EntityUid body, EntityUid part)
    {
        var condition = SEntMan.SpawnAttachedTo(surgery, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
        var ev = new SurgeryValidEvent(body, part);
        SEntMan.EventBus.RaiseLocalEvent(condition, ref ev);
        SEntMan.DeleteEntity(condition);
        return !ev.Cancelled;
    }

    private List<string> Wounds(EntityUid part)
    {
        return SEntMan.System<WoundSystem>().GetWounds(part).Select(w => w.Comp.Prototype.Id).ToList();
    }

    private EntityUid Torso(EntityUid body) => Part(body, BodyPartType.Torso);

    private EntityUid Part(EntityUid body, BodyPartType type)
    {
        return SEntMan.System<SharedBodySystem>().GetBodyChildren(body).First(p => p.Component.PartType == type).Id;
    }
}
