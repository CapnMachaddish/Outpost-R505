using System.Numerics;
using Content.Server._WG.Intimacy;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Intimacy;
using Content.Shared._White.Standing;
using Content.Shared.Buckle;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Genitals.GenitalTestHelpers;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>Persistent holds: who may take them, and what lets go.</summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class IntimacyHoldTest : IntimacySceneTest
{
    private static readonly CharacterSizeMetrics Large = new(1.6f, 1.6f, 1.2f, 1.3f);

    private static readonly SceneSetup Setup = new()
    {
        Positions = true, Continuity = true, Pairing = true,
        PlayerConsent = new[] { "WGIntimacy", "WGIntimacyFluids", "WGIntimacyStrongHolds" },
    };

    private void Resize(EntityUid body, CharacterSizeMetrics metrics) =>
        Em.EnsureComponent<BodyRigShapeComponent>(body).Metrics = metrics;

    private IntimacyRequest Request(PartnerHold hold) => new(Panel.Revision, IntimacyCommand.SetHold, hold: hold);

    [TestCase(PartnerHold.NeckLift)]
    [TestCase(PartnerHold.Lap)]
    [TestCase(PartnerHold.WallSlam)]
    [TestCase(PartnerHold.Cradle)]
    [TestCase(PartnerHold.Piggyback)]
    [TestCase(PartnerHold.Nestle)]
    public Task TakeAndRelease(PartnerHold hold) => Run(Setup, async () =>
    {
        var before = 0;
        await Pair.Client.WaitPost(() => before = SceneLines());
        await Pair.Server.WaitAssertion(() =>
        {
            Assert.That(IntimacySystem.CanLift(CharacterSizeMetrics.Standard, CharacterSizeMetrics.Standard), Is.False);
            Assert.That(IntimacySystem.CanLift(Large, CharacterSizeMetrics.Standard), Is.True);
            Assert.That(IntimacySystem.CanLift(CharacterSizeMetrics.Standard, Large), Is.False);
            Resize(Source, hold == PartnerHold.Cradle ? CharacterSizeMetrics.Standard : Large);
        });
        await Rejects(Request(hold), "Invalid size, posture or consent must reject the request.");
        await Pair.Client.WaitAssertion(() => Assert.That(SceneLines(), Is.EqualTo(before)));

        EntityUid wall = default;
        await Pair.Server.WaitPost(() => GrantConsent(Em, Source, "WGIntimacy", "WGIntimacyStrongHolds"));
        if (hold == PartnerHold.WallSlam)
            await Rejects(Request(hold), "There is no wall yet.");
        await Pair.Server.WaitAssertion(() => wall = MakePossible(hold));
        await PartnerSends(Request(hold));
        await PlayerSends(IntimacyCommand.Start, "WGEmbrace");
        var active = Panel.Revision;
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(SceneLines(), Is.EqualTo(before + 2), "One private line per pose and action.");
            Assert.That(Find<Label>("HoldStatus").Text, Is.EqualTo(Loc.GetString($"wg-intimacy-hold-follow-{hold}")));
            Assert.That(Find<Button>("ReleasePosition").VisibleInTree, Is.True);
            Assert.That(Find<Button>("DecisionStop").VisibleInTree, Is.True);
        });
        if (hold == PartnerHold.NeckLift)
            await ReleaseByHand(active);
        else
        {
            await Pair.Server.WaitAssertion(() => MakeImpossible(hold, wall));
            await WaitFor(() => Panel.Revision > active, "automatic hold release");
        }
        await Pair.Client.WaitAssertion(() =>
        {
            Assert.That(Find<Button>("DecisionStop").VisibleInTree, Is.True);
            Assert.That(Find<Button>("ReleasePosition").VisibleInTree, Is.False);
            Assert.That(SceneLines(), Is.EqualTo(before + (hold == PartnerHold.NeckLift ? 4 : 3)),
                "Release once, never on refresh.");
        });
        await PlayerSends(IntimacyCommand.Stop);
    });

    /// <summary>Set the sizes, posture and surroundings this hold needs. Returns the wall, if it needs one.</summary>
    private EntityUid MakePossible(PartnerHold hold)
    {
        switch (hold)
        {
            case PartnerHold.Cradle:
                Resize(Source, Large);
                break;
            case PartnerHold.Piggyback:
                Resize(Source, CharacterSizeMetrics.Standard);
                Resize(Target, Large);
                break;
            case PartnerHold.Nestle:
                var laying = Em.System<SharedLayingDownSystem>();
                Assert.That(laying.TryLieDown(Source), Is.True);
                Assert.That(laying.TryLieDown(Target), Is.True);
                break;
            case PartnerHold.Lap:
                Resize(Source, CharacterSizeMetrics.Standard);
                var chair = Em.SpawnAttachedTo("Chair", Player.Map.GridCoords);
                Assert.That(Em.System<SharedBuckleSystem>().TryBuckle(Target, Target, chair, popup: false), Is.True);
                break;
            case PartnerHold.WallSlam:
                var grid = Player.Map.Grid;
                Em.System<SharedMapSystem>().SetTile(grid.Owner, grid.Comp, new Vector2i(1, 0), Player.Map.Tile.Tile);
                var wall = Em.SpawnAttachedTo("WallSolid", Player.Map.GridCoords.Offset(new Vector2(1.5f, 0.5f)));
                Assert.That(Em.GetComponent<TransformComponent>(wall).Anchored, Is.True);
                var position = Em.GetComponent<TransformComponent>(wall).Coordinates;
                var transform = Em.System<SharedTransformSystem>();
                transform.SetCoordinates(Target, position.Offset(-Vector2.UnitX * 0.94f));
                transform.SetCoordinates(Source, position.Offset(-Vector2.UnitX * 1.4f));
                return wall;
        }
        return default;
    }

    private void MakeImpossible(PartnerHold hold, EntityUid wall)
    {
        switch (hold)
        {
            case PartnerHold.WallSlam:
                Em.DeleteEntity(wall);
                break;
            case PartnerHold.Nestle:
                Assert.That(Em.System<SharedLayingDownSystem>().TryStandUp(Source), Is.True);
                break;
            default:
                Resize(Source, hold == PartnerHold.Cradle ? CharacterSizeMetrics.Standard : Large);
                break;
        }
    }

    /// <summary>The hold survives a new action and a pause. An outdated release still works and starts the wait.</summary>
    private async Task ReleaseByHand(int active)
    {
        await Pair.RunTicksSync(Second * 2 + 1);
        await PartnerSends(IntimacyCommand.Start, "WGHoldHands");
        await Pair.Client.WaitAssertion(() => Assert.That(Find<Label>("HoldStatus").Text,
            Is.EqualTo(Loc.GetString("wg-intimacy-hold-follow-NeckLift"))));
        await PlayerSends(IntimacyCommand.Pause);
        await PlayerSends(new IntimacyRequest(active, IntimacyCommand.ReleaseHold));
        await PlayerSends(IntimacyCommand.Resume);
        await Pair.RunTicksSync(Second + 1);
        await Rejects(Request(PartnerHold.NeckLift), "The released partner cannot immediately reapply the pose.");
    }
}
