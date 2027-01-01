#nullable enable
using System.Numerics;
using Content.Server._Mono.NPC.HTN;
using Content.Server._WG.Drones;
using Content.Server.NPC.HTN;
using Content.Server.Shuttles.Components;
using Content.Shared._Crescent.DroneControl;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Drones;

/// <summary>The Park order takes a drone off its steering and target and brakes it, until another order comes.</summary>
[TestFixture]
[TestOf(typeof(WGDroneParkSystem))]
public sealed class WGDroneParkTest
{
    [Test]
    public async Task ParkedDroneStopsSteeringAndBrakes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var shuttle = em.EnsureComponent<ShuttleComponent>(grid);
            var drone = em.SpawnAttachedTo("DroneController", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            var control = em.GetComponent<DroneControlComponent>(drone);
            var htn = em.GetComponent<HTNComponent>(drone);
            var target = new EntityCoordinates(map.MapUid, new Vector2(200f, 0f));
            var parking = em.System<WGDroneParkSystem>();

            htn.Blackboard.SetValue(control.OrderKey, DroneConsoleConstants.CommandMove);
            htn.Blackboard.SetValue(control.TargetKey, target);
            em.System<ShipSteeringSystem>().Steer(drone, target);
            Assert.That(em.HasComponent<ShipSteererComponent>(drone), Is.True);
            Assert.That(parking.IsParked((drone, control)), Is.False);

            parking.Park((drone, control));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(em.HasComponent<ShipSteererComponent>(drone), Is.False, "A parked drone still steers.");
                Assert.That(htn.Blackboard.ContainsKey(control.TargetKey), Is.False, "It still has somewhere to go.");
                Assert.That(parking.IsParked((drone, control)), Is.True);
                Assert.That(shuttle.BodyModifier, Is.EqualTo(2.5f), "It brakes as a helm's Park does.");
            }

            htn.Blackboard.SetValue(control.OrderKey, DroneConsoleConstants.CommandMove);
            Assert.That(parking.IsParked((drone, control)), Is.False, "Another order wakes it.");
        });

        await pair.CleanReturnAsync();
    }
}