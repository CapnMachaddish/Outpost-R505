#nullable enable
using System.Numerics;
using Content.Server._Mono.NPC.HTN;
using Content.Server.NPC.HTN;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>
/// Reports 2633 and 2688: a helm's autopilot flew a ship built far from its grid origin into stationary hulls, because
/// it dodged as if the ship sat on that origin.
/// </summary>
[TestFixture]
[TestOf(typeof(ShipSteeringSystem))]
public sealed class AutopilotHullCentreTest
{
    private const int WreckSize = 20;

    /// <summary>How far ahead of the ship the wreck sits.</summary>
    private const float WreckAhead = 200f;

    /// <summary>A hull built 67 m from its origin, further than any shipyard vessel, and one built on it.</summary>
    [TestCase(40, 40)]
    [TestCase(0, 0)]
    public async Task AHelmFliesPastAWreckInFrontOfItsHull(int firstX, int firstY)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var map = await pair.CreateTestMap();
        await server.WaitPost(() => entMan.DeleteEntity(map.Grid));

        var hull = await BuildHull(pair, map.MapId, firstTile: new Vector2i(firstX, firstY));

        // Facing east, the way the helm turns it, so the hull's middle runs along a line clear of the origin's.
        var centre = Vector2.Zero;
        await server.WaitPost(() =>
        {
            transform.SetWorldPositionRotation(hull, Vector2.Zero, -Angle.FromDegrees(90));
            physics.SetLinearVelocity(hull, Vector2.Zero);
            physics.SetAngularVelocity(hull, 0f);
            var box = entMan.GetComponent<MapGridComponent>(hull).LocalAABB;
            centre = Vector2.Transform(box.Center, transform.GetWorldMatrix(hull));
        });

        var wreckCentre = centre + new Vector2(WreckAhead, 0f);
        var wreck = await BuildDebris(pair, map.MapId, WreckSize, wreckCentre - new Vector2(WreckSize / 2f));

        var helm = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            helm = FindShuttleConsole(entMan, hull);
            // Steered directly, so the planner neither sleeps nor ends the trip for its own reasons.
            var target = new EntityCoordinates(map.MapUid, new Vector2(3000f, 0f));
            var steerer = server.System<ShipSteeringSystem>().Steer(helm, target);
            Assert.That(steerer, Is.Not.Null);
            // As AutopilotMoveCompound sets them.
            steerer!.Range = 40f;
            steerer.InRangeMaxSpeed = 0.1f;
            steerer.LeadingEnabled = false;
            steerer.MaxRotateRate = 0.01f;
            steerer.AlwaysFaceTarget = true;
            entMan.GetComponent<HTNComponent>(helm).Enabled = false;
        });

        var hit = false;
        var past = false;
        var start = server.Timing.CurTime;
        while (!hit && !past && server.Timing.CurTime - start < TimeSpan.FromSeconds(60))
        {
            await server.WaitRunTicks(3);
            await server.WaitPost(() =>
            {
                var contacts = physics.GetContacts(hull);
                while (contacts.MoveNext(out var contact))
                {
                    if (contact.IsTouching && (contact.EntityA == wreck || contact.EntityB == wreck))
                        hit = true;
                }

                var box = entMan.GetComponent<MapGridComponent>(hull).LocalAABB;
                var now = Vector2.Transform(box.Center, transform.GetWorldMatrix(hull));
                past = now.X > wreckCentre.X + WreckSize;
            });
        }

        Assert.That(hit, Is.False, "The autopilot flew the hull into a wreck that never moved.");
        Assert.That(past, Is.True, "The ship never got past the wreck.");

        await pair.CleanReturnAsync();
    }
}
