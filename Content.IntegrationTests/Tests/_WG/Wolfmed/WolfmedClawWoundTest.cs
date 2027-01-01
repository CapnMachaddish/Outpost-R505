#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Body.Part;
using Content.Shared.Damage;
using Content.Shared.Weapons.Melee;
using NUnit.Framework;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>Xenonid and chimera claws leave the claw laceration; a blade does not.</summary>
[TestFixture]
[TestOf(typeof(WolfmedWoundRuleSystem))]
public sealed class WolfmedClawWoundTest : WolfmedGameTest
{
    private const string Laceration = "WGWolfmedClawLacerationWound";

    /// <summary>Both factions declare Claw on top of the unarmed attack the tool check derives.</summary>
    [TestCase("CMXenoDrone")]
    [TestCase("MobLetoferolHorror")]
    public async Task ClawsAreClawHitsTest(string clawer)
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnAttachedTo(clawer, map.GridCoords);
            Assert.That(SEntMan.System<WolfmedWoundRuleSystem>().GetCause(mob, mob, false),
                Is.EqualTo(WolfmedWoundCause.Unarmed | WolfmedWoundCause.Claw));
        });
    }

    /// <summary>
    /// A drone's claw rakes and cuts a tendon but stops short of an artery; a ravager's opens one too. Neither leaves
    /// the plain cut, and a blade's cut of the same size stays one.
    /// </summary>
    [Test]
    public async Task ClawHitLeavesALacerationTest()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var wounds = SEntMan.System<WoundSystem>();
            var s = new WolfmedScenario(SEntMan);
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var drone = SEntMan.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            var ravager = SEntMan.SpawnAttachedTo("CMXenoRavager", map.GridCoords);

            Claw(drone, body, TargetBodyPart.RightArm);
            Claw(ravager, body, TargetBodyPart.LeftArm);

            var cut = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            SEntMan.System<DamageableSystem>().TryChangeDamage(cut, WolfmedScenario.Spec("Slash", 18),
                targetPart: TargetBodyPart.RightArm);

            var right = Prototypes(wounds, s.Part(body, BodyPartType.Arm, BodyPartSymmetry.Right));
            var left = Prototypes(wounds, s.Part(body, BodyPartType.Arm, BodyPartSymmetry.Left));
            var blade = Prototypes(wounds, s.Part(cut, BodyPartType.Arm, BodyPartSymmetry.Right));
            Assert.Multiple(() =>
            {
                Assert.That(right, Does.Contain(Laceration).And.Contain("WGWolfmedTendonCutWound")
                    .And.Not.Contain("SlashWound").And.Not.Contain("WGWolfmedArterialBleedWound"),
                    "a drone's 18 Slash should rake and cut a tendon, short of an artery.");
                Assert.That(left, Does.Contain(Laceration).And.Contain("WGWolfmedArterialBleedWound"),
                    "a ravager's 36 Slash should open an artery as well.");
                Assert.That(blade, Does.Contain("SlashWound").And.Not.Contain(Laceration));
            });
        });
    }

    private void Claw(EntityUid clawer, EntityUid body, TargetBodyPart part)
    {
        var weapon = SEntMan.GetComponent<MeleeWeaponComponent>(clawer);
        SEntMan.System<DamageableSystem>().TryChangeDamage(body, weapon.Damage, origin: clawer,
            armorPenetration: weapon.ArmorPenetration, targetPart: part, tool: clawer);
    }

    private List<string> Prototypes(WoundSystem wounds, EntityUid part)
    {
        return wounds.GetWounds((part, SEntMan.GetComponent<WoundableComponent>(part)))
            .Select(wound => wound.Comp.Prototype.Id)
            .ToList();
    }
}
