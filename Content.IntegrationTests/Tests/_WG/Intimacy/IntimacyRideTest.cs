using System.Numerics;
using Content.Server.Gravity;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.RaceResomi.ShoulderSeat;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Gravity;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Intimacy;

/// <summary>A scene between a shoulder rider and their carrier leaves both sprites where they belong.</summary>
[TestFixture]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)]
public sealed class IntimacyRideTest : IntimacySceneTest
{
    private static readonly SceneSetup Setup = new() { Positions = true, Continuity = true, Pairing = true };

    [TestCase(true)]
    [TestCase(false)]
    public Task SpritesStayPut(bool playerCarries) => Run(Setup, async () =>
    {
        var carrier = playerCarries ? Target : Source;
        var rider = playerCarries ? Source : Target;
        await Pair.Server.WaitPost(() => Em.System<GravitySystem>()
            .EnableGravity(Player.Map.Grid, Em.EnsureComponent<GravityComponent>(Player.Map.Grid)));
        // Bodies bob while weightless, and finish the last bob after it ends.
        await Pair.RunTicksSync(Second * 5);
        var standing = await Offset(rider);

        await Pair.Server.WaitAssertion(() =>
        {
            // Both bodies weigh the same here, so let the rider ask for nothing.
            Em.EnsureComponent<WGShoulderPerchComponent>(rider).MassRatio = 0f;
            var ride = Em.EnsureComponent<WGShoulderRideComponent>(carrier);
            ride.Rider = rider;
            ride.Spot = Em.GetComponent<TransformComponent>(carrier).Coordinates;
            Assert.That(Em.System<SharedBuckleSystem>().StartRide(carrier, rider), Is.True);
        });
        await Pair.RunTicksSync(10);
        var carrierRest = await Offset(carrier);
        var riderRest = await Offset(rider);
        Assert.That(riderRest, Is.Not.EqualTo(standing), "Precondition: the rider isn't drawn on the shoulder.");

        await PlayerSends(IntimacyCommand.Start, "WGHoldHands");
        var moved = false;
        for (var i = 0; i < 24; i++)
        {
            await Pair.RunTicksSync(5);
            var carrierNow = await Offset(carrier);
            var riderNow = await Offset(rider);
            moved |= carrierNow != carrierRest;
            Assert.Multiple(() =>
            {
                Assert.That(Vector2.Distance(carrierNow, carrierRest), Is.LessThan(0.1f), "The carrier drifts.");
                Assert.That(Vector2.Distance(riderNow, riderRest), Is.LessThan(0.3f), "The rider drifts.");
            });
        }
        Assert.That(moved, Is.True, "Precondition: the action moves nobody.");
        await Pair.Server.WaitAssertion(() =>
            Assert.That(Em.GetComponent<BuckleComponent>(rider).BuckledTo, Is.EqualTo(carrier), "The ride ended early."));

        await PlayerSends(IntimacyCommand.Stop);
        await Pair.RunTicksSync(Second);
        Assert.That(Vector2.Distance(await Offset(carrier), carrierRest), Is.LessThan(0.001f), "The carrier isn't put back.");

        await Pair.Server.WaitPost(() => Em.System<SharedBuckleSystem>().Unbuckle(rider, null));
        await Pair.RunTicksSync(Second);
        Assert.That(Vector2.Distance(await Offset(rider), standing), Is.LessThan(0.001f), "The rider isn't put back.");
    });

    private async Task<Vector2> Offset(EntityUid body)
    {
        var offset = Vector2.Zero;
        await Pair.Client.WaitPost(() =>
            offset = Pair.Client.EntMan.GetComponent<SpriteComponent>(Pair.ToClientUid(body)).Offset);
        return offset;
    }
}
