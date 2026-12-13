#nullable enable
using System.Numerics;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Rotation;
using Content.Shared.Standing;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.EngineCompat;

/// <summary>
/// A standing body that leaves a client's view and comes back is still standing for that client. A detach takes the
/// legs out of their containers, which laid the body down on the client; since engine v297 the standing state isn't
/// re-applied on re-entry, so the viewer saw people walk about lying on their sides until they reconnected.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedBodySystem))]
public sealed class WGBodyReentryTest
{
    [Test]
    public async Task StandingBodyStaysStandingAfterLeavingAndReenteringView()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;

        await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, true));
        await pair.RunTicksSync(5);

        var map = await pair.CreateTestMap();
        NetEntity body = default;
        EntityUid player = default;
        await server.WaitPost(() =>
        {
            body = em.GetNetEntity(em.SpawnAttachedTo("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0.5f))));
            player = em.Spawn(null, new MapCoordinates(new Vector2(0.5f, 2.5f), map.MapId));
            server.PlayerMan.SetAttachedEntity(pair.Player!, player);
        });
        await pair.RunTicksSync(30);

        try
        {
            await server.WaitAssertion(() =>
            {
                var uid = em.GetEntity(body);
                var comp = em.GetComponent<BodyComponent>(uid);
                Assert.That(comp.RequiredLegs, Is.GreaterThan(0), "the body needs no legs, so losing them from view isn't tested");
                Assert.That(comp.LegEntities, Is.Not.Empty, "the body has no legs, so losing them from view isn't tested");
                Assert.That(server.System<StandingStateSystem>().IsDown(uid), Is.False, "the body isn't standing on the server");
            });
            await AssertClientStanding(pair, body, true, "before leaving");

            await server.WaitPost(() =>
                server.System<SharedTransformSystem>().SetWorldPosition(player, new Vector2(500f, 500f)));
            await pair.RunTicksSync(30);

            await AssertClientStanding(pair, body, false, "while out of view");

            await server.WaitPost(() =>
                server.System<SharedTransformSystem>().SetWorldPosition(player, new Vector2(0.5f, 2.5f)));
            await pair.RunTicksSync(30);

            await AssertClientStanding(pair, body, true, "after coming back");
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(CVars.NetPVS, false));
            await pair.RunTicksSync(10);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Checks the client has the body in view or out of it, standing, and not drawn lying.</summary>
    private static async Task AssertClientStanding(Pair.TestPair pair, NetEntity body, bool inView, string when)
    {
        var cEm = pair.Client.EntMan;
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(cEm.TryGetEntity(body, out var found), $"the client has no body {when}");
            var uid = found!.Value;
            var detached = (cEm.GetComponent<MetaDataComponent>(uid).Flags & MetaDataFlags.Detached) != 0;
            Assert.That(detached, Is.EqualTo(!inView), $"the body is {(detached ? "out of" : "in")} the client's view {when}");
            Assert.That(cEm.GetComponent<StandingStateComponent>(uid).CurrentState, Is.EqualTo(StandingState.Standing),
                $"the client has the body down {when}");

            var lying = pair.Client.System<SharedAppearanceSystem>()
                            .TryGetData<RotationState>(uid, RotationVisuals.RotationState, out var rotation)
                        && rotation == RotationState.Horizontal;
            Assert.That(lying, Is.False, $"the client draws the body lying {when}");
        });
    }
}
