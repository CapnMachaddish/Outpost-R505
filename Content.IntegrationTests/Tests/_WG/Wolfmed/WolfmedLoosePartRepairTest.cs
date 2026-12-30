#nullable enable
using System.Linq;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>A chassis part off its body says how damaged it is and takes a repair tool in hand.</summary>
[TestFixture]
public sealed class WolfmedLoosePartRepairTest : WolfmedGameTest
{
    public override PoolSettings PoolSettings => PsDisconnected;

    /// <summary>A synth's arm is taken off, examined, welded in the other hand and examined again.</summary>
    [TestCase("MobSynth", 1, "wolfmed-loose-part-slight", 1)]
    [TestCase("MobIPC", 3, "wolfmed-loose-part-moderate", 2)]
    public async Task WelderRepairsAHeldPartTest(string mobId, int hits, string line, int passes)
    {
        var map = await CreateTestMap();
        EntityUid user = default, arm = default, tool = default;
        var fuel = 0f;

        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo(mobId, map.GridCoords);
            user = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            arm = Arm(body);
            // Small enough hits that none cuts a servo, which no welder mends.
            for (var hit = 0; hit < hits; hit++)
                Damage(body, arm, 15f);
            Assert.That(SEntMan.System<WoundSystem>().GetWounds(arm).Any(), Is.True, "no breach to weld.");
            Assert.That(SEntMan.System<WolfmedBodySystem>().TryDetachPart(arm), Is.True);
            Assert.That(SEntMan.GetComponent<DamageableComponent>(arm).TotalDamage.Float(), Is.EqualTo(15f * hits).Within(0.01f));

            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(user, arm), Is.True);
            tool = SEntMan.SpawnAttachedTo("Welder", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, tool), Is.True);
            Assert.That(Examine(user, arm), Does.Contain(Line(line, arm)));

            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(tool, user), Is.True);
            fuel = SEntMan.System<SharedToolSystem>().GetWelderFuelAndCapacity(tool).fuel.Float();
            Assert.That(Use(user, tool, arm, map), Is.True, "the welder did not start on the held arm.");
        });

        // Until nothing is left to mend and the welder has stopped; the checks below say what is wrong if it never does.
        var mended = false;
        for (var second = 0; second < 30 && !mended; second++)
        {
            await RunSeconds(1);
            await Server.WaitPost(() => mended = SEntMan.GetComponent<DamageableComponent>(arm).TotalDamage.Float() <= 0f
                && SEntMan.GetComponent<DoAfterComponent>(user).DoAfters.Values.All(pass => pass.Completed || pass.Cancelled));
        }

        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<DamageableComponent>(arm).TotalDamage.Float(), Is.Zero, "damage is left on the arm.");
                Assert.That(SEntMan.System<WoundSystem>().GetWounds(arm).ToList(), Is.Empty, "the breach is still open.");
                Assert.That(SEntMan.GetComponent<DoAfterComponent>(user).DoAfters.Values.All(pass => pass.Completed || pass.Cancelled),
                    Is.True, "the welder is still going.");
                Assert.That(SEntMan.System<SharedToolSystem>().GetWelderFuelAndCapacity(tool).fuel.Float(),
                    Is.LessThanOrEqualTo(fuel - 5 * passes), "a pass must spend its fuel.");
                Assert.That(Examine(user, arm), Does.Contain(Line("wolfmed-loose-part-intact", arm)));
            });

            // Nothing left to do: the click is answered, and no pass starts.
            var before = SEntMan.GetComponent<DoAfterComponent>(user).DoAfters.Count;
            Assert.That(Use(user, tool, arm, map), Is.True);
            Assert.That(SEntMan.GetComponent<DoAfterComponent>(user).DoAfters, Has.Count.LessThanOrEqualTo(before));
        });
    }

    /// <summary>A flesh arm takes no welder and says nothing about damage.</summary>
    [Test]
    public async Task FleshPartIsLeftAloneTest()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var user = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var arm = Arm(body);
            Damage(body, arm, 15f);
            Assert.That(SEntMan.System<WolfmedBodySystem>().TryDetachPart(arm), Is.True);
            var tool = SEntMan.SpawnAttachedTo("Welder", map.GridCoords);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, tool), Is.True);
            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(tool, user), Is.True);
            Assert.That(Use(user, tool, arm, map), Is.False);
            Assert.That(Examine(user, arm), Does.Not.Contain(Line("wolfmed-loose-part-slight", arm)));
        });
    }

    private EntityUid Arm(EntityUid body) => SEntMan.System<SharedBodySystem>()
        .GetBodyChildrenOfType(body, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;

    private void Damage(EntityUid body, EntityUid part, float amount) =>
        Assert.That(SEntMan.System<WoundDamageRoutingSystem>().TryApplyPartDamage(body, part,
            new DamageSpecifier(SProtoMan.Index<DamageTypePrototype>("Slash"), amount), ignoreResistances: true), Is.True);

    private bool Use(EntityUid user, EntityUid tool, EntityUid target, TestMapData map)
    {
        var interact = new InteractUsingEvent(user, tool, target, map.GridCoords);
        SEntMan.EventBus.RaiseLocalEvent(target, interact);
        return interact.Handled;
    }

    private string Examine(EntityUid user, EntityUid target) =>
        SEntMan.System<ExamineSystemShared>().GetExamineText(target, user).ToMarkup();

    private string Line(string id, EntityUid target) =>
        Server.ResolveDependency<ILocalizationManager>().GetString(id, ("target", target));
}