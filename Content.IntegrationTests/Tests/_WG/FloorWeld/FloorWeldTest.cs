#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Construction.Components;
using Content.Server.Rotatable;
using Content.Shared._WG.FloorWeld;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.FloorWeld;

/// <summary>Things welded to the floor can't be rotated, unwrenched or pried apart until the weld is cut.</summary>
[TestOf(typeof(WGFloorWeldSystem))]
public sealed class FloorWeldTest : InteractionTest
{
    [Test]
    public async Task WeldedBeltStaysPut()
    {
        await SpawnTarget("ConveyorBelt");
        await UseWeldVerb("wg-floor-weld-verb");
        AssertComp<WGFloorWeldComponent>();
        Assert.That(CEntMan.HasComponent<WGFloorWeldComponent>(CTarget!.Value), Is.True, "The client wasn't told of the weld.");

        Assert.That(await Rotate(), Is.False, "A welded belt was rotated by key.");
        await Server.WaitAssertion(() => Assert.That(RotateVerbs(), Is.Zero, "A welded belt still offered rotation verbs."));
        await InteractUsing(Pry);
        AssertPrototype("ConveyorBelt");

        await UseWeldVerb("wg-floor-weld-verb-cut");
        AssertComp<WGFloorWeldComponent>(false);
        Assert.That(await Rotate(), Is.True, "A belt cut loose stayed stuck.");
        await Server.WaitAssertion(() => Assert.That(RotateVerbs(), Is.Not.Zero));
        await InteractUsing(Pry);
        AssertPrototype("ConveyorBeltAssembly");
    }

    [Test]
    public async Task WeldedMachineStaysTogether()
    {
        await SpawnTarget("Autolathe");
        await UseWeldVerb("wg-floor-weld-verb");

        await Interact(Screw, Pry);
        AssertPrototype("Autolathe");

        await UseWeldVerb("wg-floor-weld-verb-cut");
        await InteractUsing(Pry);
        AssertPrototype("MachineFrame");
    }

    [Test]
    public async Task WeldedMachineStaysAnchored()
    {
        await SpawnTarget("Autolathe");
        await UseWeldVerb("wg-floor-weld-verb");
        await InteractUsing(Wrench);
        AssertAnchored();

        await UseWeldVerb("wg-floor-weld-verb-cut");
        await InteractUsing(Wrench);
        AssertAnchored(false);
    }

    [Test]
    public async Task WeldedFrameTakesNoBoard()
    {
        await SpawnTarget("MachineFrame");
        await Server.WaitPost(() => Transform.AnchorEntity(STarget!.Value));
        await UseWeldVerb("wg-floor-weld-verb");

        await InteractUsing("AutolatheMachineCircuitboard");
        Assert.That(SEntMan.GetComponent<MachineFrameComponent>(STarget!.Value).HasBoard, Is.False, "A welded frame took a board.");
        Assert.That(Hands.ActiveHandEntity, Is.Not.Null, "The refused board left the hand.");

        await DeleteHeldEntity();
        await UseWeldVerb("wg-floor-weld-verb-cut");
        await InteractUsing("AutolatheMachineCircuitboard");
        Assert.That(SEntMan.GetComponent<MachineFrameComponent>(STarget!.Value).HasBoard, Is.True, "A frame cut loose took no board.");
    }

    [Test]
    public async Task AWeldFinishedMidWrenchHolds()
    {
        await SpawnTarget("Autolathe");
        await InteractUsing(Wrench, awaitDoAfters: false);
        // Someone else's weld finishes while the wrench is still turning.
        await Server.WaitPost(() => SEntMan.AddComponent<WGFloorWeldComponent>(STarget!.Value));
        await AwaitDoAfters();
        AssertAnchored();
    }

    [Test]
    public async Task OnlyAnchoredThingsAreWelded()
    {
        await SpawnTarget("Autolathe");
        await UseWeldVerb("wg-floor-weld-verb");

        // Torn loose some other way, it leaves its weld behind and offers no new one.
        await Server.WaitPost(() => Transform.Unanchor(STarget!.Value));
        await RunTicks(5);
        AssertComp<WGFloorWeldComponent>(false);
        await PlaceInHands(Weld);
        await Server.WaitAssertion(() => Assert.That(WeldVerb("wg-floor-weld-verb"), Is.Null, "Something loose could be welded."));

        // A locker welds shut instead.
        await SpawnTarget("ClosetTool");
        await Server.WaitPost(() => Transform.AnchorEntity(STarget!.Value));
        await Server.WaitAssertion(() => Assert.That(WeldVerb("wg-floor-weld-verb"), Is.Null, "A locker could be welded to the floor."));
    }

    private async Task UseWeldVerb(string text)
    {
        await PlaceInHands(Weld);
        await Server.WaitAssertion(() =>
        {
            var verb = WeldVerb(text);
            Assert.That(verb, Is.Not.Null, $"No {text} verb.");
            SEntMan.System<SharedVerbSystem>().ExecuteVerb(verb!, SPlayer, STarget!.Value);
        });
        await RunTicks(1);
        await AwaitDoAfters();
    }

    private Verb? WeldVerb(string text)
    {
        return SEntMan.System<SharedVerbSystem>().GetLocalVerbs(STarget!.Value, SPlayer, typeof(InteractionVerb))
            .SingleOrDefault(v => v.Text == Loc.GetString(text));
    }

    private int RotateVerbs()
    {
        return SEntMan.System<SharedVerbSystem>().GetLocalVerbs(STarget!.Value, SPlayer, typeof(Verb))
            .Count(v => v.Category?.Text == VerbCategory.Rotate.Text);
    }

    /// <summary>Presses the rotate key on the target; whether it turned.</summary>
    private async Task<bool> Rotate()
    {
        var turned = false;
        await Server.WaitPost(() =>
        {
            var target = STarget!.Value;
            var before = Xform(target).LocalRotation;
            var rotatable = SEntMan.System<RotatableSystem>();
            rotatable.HandleRotateObjectClockwise(ServerSession, Position(target), target);
            var clockwise = !Xform(target).LocalRotation.EqualsApprox(before);
            before = Xform(target).LocalRotation;
            rotatable.HandleRotateObjectCounterclockwise(ServerSession, Position(target), target);
            var counterclockwise = !Xform(target).LocalRotation.EqualsApprox(before);
            Assert.That(clockwise, Is.EqualTo(counterclockwise), "Only one of the two rotate keys worked.");
            turned = clockwise;
        });
        return turned;
    }
}
