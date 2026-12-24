#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.RaceDiona;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._WG.RaceDiona;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>A Diona's arm works on someone else, plays its tricks there, and is one arm at every moment of the way back.</summary>
[TestFixture]
[TestOf(typeof(WGLendArmSystem))]
public sealed class LendArmTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobDiona
  id: WGTestDionaLender
  components:
  - type: WGArmLender
    cooldown: 0
    holdTime: 1
    hurtWait: 60
    regrowTime: 1
    regrowInterval: 1
    actions: [ WGActionArmWave, WGActionArmHold ]
    newArms:
      Left: LeftArmDiona
      Right: RightArmDiona
    newHands:
      Left: LeftHandDiona
      Right: RightHandDiona

- type: entity
  id: WGTestDionaLenderLamp
  components:
  - type: PointLight
    radius: 8
    energy: 8
";

    [Test]
    public async Task LendsTricksAndComesHome()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var arms = entMan.System<WGLendArmSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var bodies = entMan.System<SharedBodySystem>();

        Entity<WGArmLenderComponent> diona = default;
        EntityUid human = default, pen = default;
        var looks = 0;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            var body = entMan.SpawnAttachedTo("WGTestDionaLender", DionaTestKit.At(map.Grid, 2, 2));
            DionaTestKit.Protect(entMan, body);
            diona = (body, entMan.GetComponent<WGArmLenderComponent>(body));
            human = entMan.SpawnAttachedTo("MobHuman", DionaTestKit.At(map.Grid, 3, 2));
            DionaTestKit.Protect(entMan, human);
            entMan.SpawnAttachedTo("WGTestDionaLenderLamp", DionaTestKit.At(map.Grid, 3, 3));
            Assert.That(arms.Lend(diona, human), Is.False, "gave a third arm to someone whole");

            looks = entMan.GetComponent<HumanoidAppearanceComponent>(human).CustomBaseLayers.Count;
            var lost = bodies.GetBodyChildrenOfType(human, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
            Assert.That(entMan.System<WolfmedBodySystem>().TryDetachPart(lost), Is.True);
            entMan.DeleteEntity(lost);
            Assert.That(Hands(entMan, human), Is.EqualTo(1));

            Assert.That(arms.Lend(diona, human), Is.True);
            Assert.That(Hands(entMan, human), Is.EqualTo(2), "the wooden hand doesn't work");
            Assert.That(Hands(entMan, diona), Is.EqualTo(1), "it lent a hand and kept it");
            Assert.That(diona.Comp!.ActionEntities, Has.Count.EqualTo(2));
            Assert.That(arms.Lend(diona, human), Is.False);

            pen = entMan.SpawnAttachedTo("Pen", DionaTestKit.At(map.Grid, 3, 2));
            var wooden = entMan.GetComponent<HandsComponent>(human).Hands.Values.Single(hand => hand.Location == HandLocation.Left);
            Assert.That(hands.TryPickup(human, pen, wooden), Is.True);
            Assert.That(arms.TryTrick(diona, Lent(entMan, diona), WGArmGesture.Hold), Is.True);
            Assert.That(hands.TryDrop(human, pen), Is.False, "didn't hold on");
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(arms.TryTrick(diona, Lent(entMan, diona), WGArmGesture.LetGo), Is.True);
            Assert.That(hands.IsHolding(human, pen), Is.False, "never let go");

            var hurt = new DamageSpecifier();
            hurt.DamageDict["Blunt"] = 5;
            entMan.System<DamageableSystem>().TryChangeDamage(human, hurt, ignoreResistances: true);
            Assert.That(arms.TryTrick(diona, Lent(entMan, diona), WGArmGesture.LetGo), Is.False, "meddled in a fight");
            Assert.That(arms.TryTrick(diona, Lent(entMan, diona), WGArmGesture.Wave), Is.True);

            arms.End(Lent(entMan, diona));
            Assert.That(Hands(entMan, human), Is.EqualTo(1));
            Assert.That(entMan.HasComponent<WGArmWearerComponent>(human), Is.False);
            Assert.That(entMan.GetComponent<HumanoidAppearanceComponent>(human).CustomBaseLayers, Has.Count.EqualTo(looks), "kept the look of it");
            Assert.That(diona.Comp!.ActionEntities, Is.Empty);
            Assert.That(Nymphs(entMan), Has.Count.EqualTo(1));
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(Nymphs(entMan), Is.Empty, "the nymph stayed a nymph beside its Diona");
            Assert.That(Hands(entMan, diona), Is.EqualTo(2), "didn't get its arm back");
            Assert.That(diona.Comp!.Lent, Is.Null);

            // Only its own wood, with nothing in it.
            var own = bodies.GetBodyChildrenOfType(diona, BodyPartType.Arm).First(arm => arm.Component.Symmetry == BodyPartSymmetry.Left).Id;
            entMan.EnsureComponent<CyberneticsComponent>(own);
            Assert.That(arms.Lend(diona, human), Is.False, "lent an arm with hardware in it");
            entMan.RemoveComponent<CyberneticsComponent>(own);

            // Lost on the way, with something in its grip: that is let go, and another has to grow.
            Assert.That(arms.Lend(diona, human), Is.True);
            var fitting = new WGOperationAttemptEvent(diona, diona.Comp!.Lent!.Value, null);
            entMan.EventBus.RaiseLocalEvent(human, ref fitting);
            Assert.That(fitting.Cancelled, Is.True, "an augment could go home with the arm");
            var wooden = entMan.GetComponent<HandsComponent>(human).Hands.Values.Single(hand => hand.Location == HandLocation.Left);
            Assert.That(hands.TryPickup(human, pen, wooden), Is.True);
            Assert.That(arms.TryTrick(diona, Lent(entMan, diona), WGArmGesture.Hold), Is.True);
            Assert.That(entMan.HasComponent<UnremoveableComponent>(pen), Is.True);
            entMan.DeleteEntity(diona.Comp!.Lent);
            Assert.That(entMan.HasComponent<UnremoveableComponent>(pen), Is.False);
            Assert.That(diona.Comp!.Regrowing, Is.Not.Null);
            Assert.That(entMan.HasComponent<WGArmWearerComponent>(human), Is.False);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(diona.Comp!.Regrowing, Is.Null, "grew no arm in the light");
            Assert.That(Hands(entMan, diona), Is.EqualTo(2));

            // Cut off by somebody else, which drops the hand by itself.
            Assert.That(arms.Lend(diona, human), Is.True);
            Assert.That(entMan.System<WolfmedBodySystem>().TryDetachPart(diona.Comp!.Lent!.Value), Is.True);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() =>
        {
            Assert.That(diona.Comp!.Lent, Is.Null, "an arm that was cut off didn't come home");
            Assert.That(Hands(entMan, diona), Is.EqualTo(2), "came home without its hand");
        });
        await pair.CleanReturnAsync();
    }

    private static int Hands(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<HandsComponent>(uid).Count;
    }

    private static Entity<WGLentArmComponent> Lent(IEntityManager entMan, Entity<WGArmLenderComponent> diona)
    {
        var arm = diona.Comp.Lent!.Value;
        return (arm, entMan.GetComponent<WGLentArmComponent>(arm));
    }

    private static List<EntityUid> Nymphs(IEntityManager entMan)
    {
        var nymphs = new List<EntityUid>();
        var query = entMan.EntityQueryEnumerator<WGArmNymphComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            nymphs.Add(uid);
        }

        return nymphs;
    }
}
