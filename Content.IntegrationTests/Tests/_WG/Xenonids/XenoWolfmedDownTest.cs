#nullable enable
using System.Threading.Tasks;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.IntegrationTests.Tests._WG.Wolfmed.Scenarios;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Server.NPC.HTN;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Headbite;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Weapons.Melee;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>
/// Xeno claws against Wolfmed: a human goes down within a few swings, sooner than the old split Brute
/// claws managed, and Headbite takes a body that is Downed rather than critical.
/// </summary>
[TestFixture]
public sealed class XenoWolfmedDownTest : WolfmedGameTest
{
    private static readonly ProtoId<DamageGroupPrototype> BruteGroup = "Brute";

    private static readonly TargetBodyPart[] Rotation =
    [
        TargetBodyPart.Torso, TargetBodyPart.LeftArm, TargetBodyPart.RightLeg, TargetBodyPart.RightArm,
        TargetBodyPart.LeftLeg,
    ];

    /// <summary>
    /// One claw a second round the body, on a fresh human each way, bare or in a T2 or T3 suit: the claws as they ship,
    /// and the same total as RMC's split Brute with no claw cause or penetration, which is what they did before.
    /// </summary>
    // Measured, then one hit of slack each. Now / split Brute: drone 7/10, 13/16, 15/19; warrior 3/6, 7/11, 9/13;
    // ravager 3/5, 4/9, 4/10; horror (its own claws without the cause and penetration) 8/12, 13/25, 14/30.
    [TestCase("CMXenoDrone", "", 8)]
    [TestCase("CMXenoDrone", "ClothingOuterHardsuitM82c", 14)]
    [TestCase("CMXenoDrone", "ClothingOuterHardsuitM86", 16)]
    [TestCase("CMXenoWarrior", "", 4)]
    [TestCase("CMXenoWarrior", "ClothingOuterHardsuitM82c", 8)]
    [TestCase("CMXenoWarrior", "ClothingOuterHardsuitM86", 10)]
    [TestCase("CMXenoRavager", "", 4)]
    [TestCase("CMXenoRavager", "ClothingOuterHardsuitM82c", 5)]
    [TestCase("CMXenoRavager", "ClothingOuterHardsuitM86", 5)]
    [TestCase("MobLetoferolHorror", "", 9)]
    [TestCase("MobLetoferolHorror", "ClothingOuterHardsuitM82c", 14)]
    [TestCase("MobLetoferolHorror", "ClothingOuterHardsuitM86", 15)]
    public async Task ClawsDownAHumanTest(string clawer, string armor, int most)
    {
        var map = await CreateTestMap();
        var now = await HitsToDown(map, clawer, armor, false);
        var before = await HitsToDown(map, clawer, armor, true);
        TestContext.Out.WriteLine($"MEASURE {clawer} vs {(armor == "" ? "bare" : armor)}: Downed on hit {now?.ToString() ?? "never"}, split Brute {before?.ToString() ?? "never"}");

        Assert.Multiple(() =>
        {
            Assert.That(now ?? int.MaxValue, Is.LessThanOrEqualTo(most), $"{clawer} took too long to down a human.");
            Assert.That(now ?? int.MaxValue, Is.LessThanOrEqualTo(before ?? int.MaxValue),
                "the concentrated claws should down no later than the split Brute did.");
        });
    }

    /// <summary>A Downed body stays alive to the mob state, and Headbite takes it all the same; a corpse it doesn't.</summary>
    [Test]
    public async Task HeadbiteTakesADownedTargetTest()
    {
        var map = await CreateTestMap();
        var s = new WolfmedScenario(SEntMan);
        var headbite = SEntMan.System<XenoHeadbiteSystem>();
        EntityUid body = default;
        await Server.WaitPost(() => body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords));
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
            Assert.That(headbite.IsHeadbiteable(body), Is.False, "a human on their feet can't be headbitten."));

        await Server.WaitPost(() =>
            SEntMan.System<WolfmedConsciousnessSystem>().SetExternalPressure(body, "test", 0.75f));
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(s.State(body), Is.EqualTo(WolfmedConsciousness.Downed));
            Assert.That(SEntMan.System<MobStateSystem>().IsCritical(body), Is.False);
            Assert.That(headbite.IsHeadbiteable(body), Is.True);
        });

        await Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead));
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
            Assert.That(headbite.IsHeadbiteable(body), Is.False, "a corpse, Unconscious to Wolfmed, was headbiteable."));
    }

    /// <summary>A Downed body a xeno or fleshbeast is pulling can't struggle free: resisting starts no struggle.</summary>
    [TestCase("CMXenoDrone")]
    [TestCase("MobLetoferolHorror")]
    public async Task DownedCantStruggleOutTest(string clawer)
    {
        var map = await CreateTestMap();
        var s = new WolfmedScenario(SEntMan);
        EntityUid body = default, puller = default;
        await Server.WaitPost(() =>
        {
            body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            puller = SEntMan.SpawnAttachedTo(clawer, map.GridCoords);
            SEntMan.RemoveComponent<HTNComponent>(puller);
            SEntMan.System<WolfmedConsciousnessSystem>().SetExternalPressure(body, "test", 0.75f);
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(s.State(body), Is.EqualTo(WolfmedConsciousness.Downed));
            Assert.That(SEntMan.System<PullingSystem>().TryStartPull(puller, body), Is.True, $"{clawer} couldn't grab a Downed human.");

            var resist = new StopBeingPulledAlertEvent();
            SEntMan.EventBus.RaiseLocalEvent(body, (object) resist, true);
            Assert.Multiple(() =>
            {
                Assert.That(resist.Handled, Is.True);
                Assert.That(SEntMan.GetComponent<PullableComponent>(body).Puller, Is.EqualTo(puller));
                Assert.That(SEntMan.TryGetComponent(body, out DoAfterComponent? doAfter) && doAfter.DoAfters.Count > 0,
                    Is.False, "resisting a xeno or fleshbeast's grip started a struggle.");
            });
        });
    }

    /// <summary>The hit on which a fresh human first leaves Up, or null if thirty don't do it.</summary>
    private async Task<int?> HitsToDown(TestMapData map, string xenoProto, string armor, bool splitBrute)
    {
        var s = new WolfmedScenario(SEntMan);
        var consc = SEntMan.System<WolfmedConsciousnessSystem>();
        var brute = Server.ResolveDependency<IPrototypeManager>().Index(BruteGroup);
        EntityUid body = default, xeno = default;
        await Server.WaitPost(() =>
        {
            body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            xeno = SEntMan.SpawnAttachedTo(xenoProto, map.GridCoords);
            // Its own AI would land blows the count doesn't see.
            SEntMan.RemoveComponent<HTNComponent>(xeno);
            // The old claws were plain unarmed hits: the attacker as the tool, without the Claw cause.
            if (splitBrute)
                SEntMan.RemoveComponent<WolfmedDamageCauseComponent>(xeno);
            if (armor != "")
            {
                var suit = SEntMan.SpawnAttachedTo(armor, map.GridCoords);
                Assert.That(SEntMan.System<InventorySystem>().TryEquip(body, suit, "outerClothing", silent: true, force: true));
            }
        });
        await RunSeconds(1);

        int? downed = null;
        for (var hit = 1; hit <= 30 && downed == null; hit++)
        {
            var current = hit;
            await Server.WaitPost(() =>
            {
                var weapon = SEntMan.GetComponent<MeleeWeaponComponent>(xeno);
                var part = Rotation[(current - 1) % Rotation.Length];
                var damageable = SEntMan.System<DamageableSystem>();
                if (splitBrute)
                {
                    // A xeno's claws were split Brute; a fleshbeast's types are unchanged, it only lacked the cause and penetration.
                    var old = SEntMan.HasComponent<XenoComponent>(xeno)
                        ? new DamageSpecifier(brute, weapon.Damage.GetTotal())
                        : weapon.Damage;
                    damageable.TryChangeDamage(body, old, origin: xeno, targetPart: part, tool: xeno);
                }
                else
                {
                    damageable.TryChangeDamage(body, weapon.Damage, origin: xeno,
                        armorPenetration: weapon.ArmorPenetration, targetPart: part, tool: xeno);
                }
            });
            await RunSeconds(1);
            await Server.WaitAssertion(() =>
            {
                TestContext.Out.WriteLine($"{xenoProto}{(splitBrute ? " split" : "")} hit {current}: " +
                    $"pain {consc.GetUncappedPain(body):0.#} blood {s.Blood(body):0.##} state {s.State(body)}");
                if (s.State(body) != WolfmedConsciousness.Up)
                    downed = current;
            });
        }

        await Server.WaitPost(() =>
        {
            SEntMan.DeleteEntity(xeno);
            SEntMan.DeleteEntity(body);
        });
        return downed;
    }
}
