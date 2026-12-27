#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.RaceArachnid.SpareLegs;
using Content.Server._WG.Wolfmed.Consciousness;
using Content.Shared._Shitmed.Body.Events;
using Content.Shared._WG.RaceArachnid.SpareLegs;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Standing;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceArachnid;

/// <summary>With both legs gone an Arachnid can creep on its back limbs, until it is knocked down or a leg works again.</summary>
[TestFixture]
[TestOf(typeof(WGSpareLegsSystem))]
public sealed class SpareLegsTest
{
    /// <summary>40% of a healthy body's run.</summary>
    private const float Creep = 0.4f * MovementSpeedModifierComponent.DefaultBaseSprintSpeed;

    [Test]
    public async Task CreepsUntilKnockedDown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ArachnidTestKit.Deck(pair);
        var system = server.System<WGSpareLegsSystem>();
        var standing = server.System<StandingStateSystem>();
        var hands = server.System<SharedHandsSystem>();

        Entity<WGSpareLegsComponent> spider = default;
        await server.WaitPost(() =>
        {
            var uid = ArachnidTestKit.PlaceBody(entMan, map, ArachnidTestKit.Arachnid, 2, 2);
            spider = (uid, entMan.GetComponent<WGSpareLegsComponent>(uid));
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            entMan.System<WolfmedConsciousnessSystem>().Refresh(spider);
            Assert.That(system.TryRise(spider), Is.False, "got up with two good legs");
            Assert.That(spider.Comp!.ActionEntity, Is.Null, "the action shows with two good legs");

            SetLeg(entMan, spider, 0, false);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TryRise(spider), Is.False, "got up with one good leg");
            SetLeg(entMan, spider, 1, false);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(standing.IsDown(spider), Is.True, "Precondition: it stands without legs.");
            Assert.That(spider.Comp!.ActionEntity, Is.Not.Null, "no action without legs");
            Assert.That(system.TryRise(spider), Is.True);
        });
        await pair.RunSeconds(4);

        await server.WaitAssertion(() => Assert.That(standing.IsDown(spider), Is.True, "up too early"));
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOnSpareLegsComponent>(spider.Owner), Is.True);
            Assert.That(standing.IsDown(spider), Is.False);
            var speed = entMan.GetComponent<MovementSpeedModifierComponent>(spider.Owner);
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(Creep).Within(0.05f));
            Assert.That(speed.CurrentWalkSpeed, Is.EqualTo(speed.CurrentSprintSpeed).Within(0.01f), "it can still run");

            var axe = ArachnidTestKit.Place(entMan, map, "FireAxe", 2, 2);
            Assert.That(hands.TryPickupAnyHand(spider, axe), Is.True, "it can't hold one item");
            Assert.That(hands.TryPickupAnyHand(spider, ArachnidTestKit.Place(entMan, map, "Paper", 2, 2)), Is.False, "it holds two");
            Assert.That(server.System<SharedWieldableSystem>().TryWield(axe, entMan.GetComponent<WieldableComponent>(axe), spider), Is.False);

            standing.Down(spider);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOnSpareLegsComponent>(spider.Owner), Is.False, "a knockdown didn't end it");
            standing.Stand(spider);
            Assert.That(standing.IsDown(spider), Is.True, "it stands without legs");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HealingPutsItBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ArachnidTestKit.Deck(pair);
        var system = server.System<WGSpareLegsSystem>();
        var standing = server.System<StandingStateSystem>();

        Entity<WGSpareLegsComponent> spider = default;
        var before = 0f;
        await server.WaitPost(() =>
        {
            var uid = ArachnidTestKit.PlaceBody(entMan, map, ArachnidTestKit.Arachnid, 2, 2);
            spider = (uid, entMan.GetComponent<WGSpareLegsComponent>(uid));
        });
        await pair.RunSeconds(2);

        await server.WaitPost(() =>
        {
            entMan.System<WolfmedConsciousnessSystem>().Refresh(spider);
            before = entMan.GetComponent<MovementSpeedModifierComponent>(spider.Owner).CurrentSprintSpeed;
            SetLeg(entMan, spider, 0, false);
            SetLeg(entMan, spider, 1, false);
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(system.TryRise(spider), Is.True));
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOnSpareLegsComponent>(spider.Owner), Is.True);
            SetLeg(entMan, spider, 0, true);
            SetLeg(entMan, spider, 1, true);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGOnSpareLegsComponent>(spider.Owner), Is.False, "healed, and still on the back limbs");
            Assert.That(standing.IsDown(spider), Is.False);
            Assert.That(entMan.GetComponent<MovementSpeedModifierComponent>(spider.Owner).CurrentSprintSpeed,
                Is.EqualTo(before).Within(0.05f), "healed, and still slow");
            Assert.That(entMan.GetComponent<BodyComponent>(spider.Owner).RequiredLegs, Is.EqualTo(2));
            Assert.That(spider.Comp!.ActionEntity, Is.Null);

            // Losing them again puts it on the floor as before.
            SetLeg(entMan, spider, 0, false);
            SetLeg(entMan, spider, 1, false);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() => Assert.That(standing.IsDown(spider), Is.True, "it walks without legs"));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyArachnids()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            Assert.That(prototypes.Index<EntityPrototype>("MobHuman").HasComp<WGSpareLegsComponent>(server.EntMan.ComponentFactory), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Switches a leg off or on, as an EMP does to a cybernetic one.</summary>
    private static void SetLeg(IEntityManager entMan, EntityUid body, int index, bool on)
    {
        List<EntityUid> legs = entMan.System<SharedBodySystem>().GetBodyChildrenOfType(body, BodyPartType.Leg)
            .Select(leg => leg.Id).OrderBy(leg => leg.Id).ToList();
        Assert.That(legs, Has.Count.EqualTo(2));

        // Or any change in its damage would switch it on again.
        entMan.GetComponent<BodyPartComponent>(legs[index]).CanEnable = on;
        var ev = new BodyPartEnableChangedEvent(on);
        entMan.EventBus.RaiseLocalEvent(legs[index], ref ev);
    }
}
