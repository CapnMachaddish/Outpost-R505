#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server._WG.RaceOni.OneArm;
using Content.Server.Carrying;
using Content.Shared._WG.RaceOni.OneArm;
using Content.Shared.Carrying;
using Content.Shared.Hands.Components;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.RaceOni;

/// <summary>An Oni can choose to carry a human on one arm, a little slower. The next carry is the usual one again.</summary>
[TestFixture]
[TestOf(typeof(WGOneArmCarrySystem))]
public sealed class OneArmCarryTest
{
    [Test]
    public async Task OneArmIsAChoice()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await OniTestFloor.Lay(pair);
        var system = server.System<WGOneArmCarrySystem>();
        var carrying = server.System<CarryingSystem>();

        EntityUid oni = default, human = default, peer = default;
        var oneArm = 0f;
        await server.WaitPost(() =>
        {
            oni = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0));
            human = OniTestFloor.Body(entMan, "MobHuman", OniTestFloor.At(map, 0).Offset(new Vector2(0.8f, 0f)));
            peer = OniTestFloor.Body(entMan, "MobOni", OniTestFloor.At(map, 0).Offset(new Vector2(-0.8f, 0f)));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var strong = (oni, entMan.GetComponent<WGOneArmCarrierComponent>(oni));
            Assert.That(system.CanHold(strong, peer), Is.False, "carried another Oni on one arm");
            Assert.That(system.CanHold(strong, human), Is.True);
            Assert.That(system.TryStart(strong, human), Is.True);
        });
        await pair.RunSeconds(7);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<BeingCarriedComponent>(human, out var carried), Is.True, "never picked them up");
            Assert.That(carried!.Carrier, Is.EqualTo(oni));
            Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.EqualTo(1));
            oneArm = entMan.GetComponent<CarryingSlowdownComponent>(oni).WalkModifier;
            carrying.DropCarried(oni, human);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.EqualTo(2));
            server.System<SharedVerbSystem>().GetLocalVerbs(human, oni, typeof(AlternativeVerb))
                .Single(verb => verb.Text == Loc.GetString("carry-verb")).Act!.Invoke();
        });
        await pair.RunSeconds(7);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<BeingCarriedComponent>(human), Is.True, "the usual carry no longer works");
            Assert.That(entMan.GetComponent<HandsComponent>(oni).CountFreeHands(), Is.Zero, "the last choice still counted");
            Assert.That(oneArm, Is.EqualTo(entMan.GetComponent<CarryingSlowdownComponent>(oni).WalkModifier * 0.9f).Within(0.001f));
            carrying.DropCarried(oni, human);
        });

        await pair.CleanReturnAsync();
    }
}
