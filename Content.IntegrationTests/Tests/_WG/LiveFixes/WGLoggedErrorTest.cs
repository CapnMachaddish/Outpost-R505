#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server.Abilities.Felinid;
using Content.Server.Atmos.EntitySystems;
using Content.Server.SurveillanceCamera;
using Content.Shared._Mono.Shuttles;
using Content.Shared._WG.RMCCore.Gibbing;
using Content.Shared.Actions.Events;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>Ordinary play that logged an error on the live server on 20 to 22 December; an error fails the test.</summary>
[TestFixture]
public sealed class WGLoggedErrorTest
{
    /// <summary>A map without an atmosphere gives space gas for every tile asked for.</summary>
    [Test]
    public async Task SpaceMapGivesSpaceGas()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var space = entMan.System<SharedMapSystem>().CreateMap();
            var mixtures = entMan.System<AtmosphereSystem>().GetTileMixtures(null, space, new List<Vector2i> { Vector2i.Zero, Vector2i.One });
            Assert.That(mixtures, Has.Length.EqualTo(2));
            Assert.That(mixtures!.All(m => m is { TotalMoles: 0f }));
            entMan.DeleteEntity(space);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Scattering a body's things drops a coat's hood, which has no physics to be thrown with.</summary>
    [Test]
    public async Task WornHoodIsScattered()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var inventory = entMan.System<InventorySystem>();
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var hood = entMan.SpawnAttachedTo("ClothingHeadHatHoodWinterDefault", map.GridCoords);
            Assert.That(inventory.TryEquip(body, hood, "head", silent: true, force: true), "The hood didn't go on.");

            entMan.System<RMCGibSystem>().ScatterInventoryItems(body);
            Assert.That(inventory.TryGetSlotEntity(body, "head", out _), Is.False, "The hood is still worn.");

            entMan.DeleteEntity(hood);
            entMan.DeleteEntity(body);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A felinid that eats the mouse in its hand loses the action once.</summary>
    [Test]
    public async Task FelinidEatsAMouse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var felinid = entMan.SpawnAttachedTo("MobFelinid", map.GridCoords);
            var mouse = entMan.SpawnAttachedTo("MobMouse", map.GridCoords);
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(felinid, mouse, checkActionBlocker: false), "The mouse wasn't picked up.");
            var comp = entMan.GetComponent<FelinidComponent>(felinid);
            Assert.That(comp.EatActionTarget, Is.EqualTo(mouse));

            entMan.EventBus.RaiseLocalEvent(felinid, new EatMouseActionEvent { Performer = felinid });
            Assert.That(entMan.EntityExists(mouse), Is.False, "The mouse wasn't eaten.");
            Assert.That(comp.EatActionTarget, Is.Null);

            entMan.DeleteEntity(felinid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An autopilot order to a map that is gone is ignored.</summary>
    [Test]
    public async Task AutopilotToADeletedMapIsIgnored()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var gone = entMan.System<SharedMapSystem>().CreateMap(out var goneId);
            entMan.DeleteEntity(gone);

            var console = entMan.SpawnAttachedTo("ComputerShuttle", map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(console, new ShuttleConsoleAutopilotPositionMessage
            {
                Coordinates = new MapCoordinates(Vector2.Zero, goneId),
                Angle = Angle.Zero,
            });

            entMan.DeleteEntity(console);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A player who leaves the body watching a camera stops getting the camera's view.</summary>
    [Test]
    public async Task CameraViewEndsWithoutItsPlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var cameras = entMan.System<SurveillanceCameraSystem>();
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var camera = entMan.SpawnAttachedTo("SurveillanceCameraGeneral", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);

            cameras.AddActiveViewer(camera, body);
            Assert.That(pair.Player!.ViewSubscriptions, Does.Contain(camera));

            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            cameras.RemoveActiveViewer(camera, body);
            Assert.That(pair.Player!.ViewSubscriptions, Does.Not.Contain(camera), "The player still gets the camera's view.");

            entMan.DeleteEntity(camera);
            entMan.DeleteEntity(body);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A gun aimed at something deleted ends its burst, and keeps its round.</summary>
    [Test]
    public async Task BurstAtADeletedTargetEnds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var gun = entMan.SpawnAttachedTo("WeaponRevolverPython", map.GridCoords);
            var comp = entMan.GetComponent<GunComponent>(gun);
            var ammo = entMan.GetComponent<RevolverAmmoProviderComponent>(gun);
            var index = ammo.CurrentIndex;
            var gone = entMan.SpawnAttachedTo("Crowbar", map.GridCoords);
            entMan.DeleteEntity(gone);

            comp.BurstActivated = true;
            entMan.System<SharedGunSystem>().AttemptShoot(gun, gun, comp, new EntityCoordinates(gone, Vector2.Zero));

            Assert.Multiple(() =>
            {
                Assert.That(comp.BurstActivated, Is.False, "The burst goes on.");
                Assert.That(comp.ShootCoordinates, Is.Null, "The gun still aims at what is gone.");
                Assert.That(ammo.CurrentIndex, Is.EqualTo(index), "A round was spent.");
            });

            entMan.DeleteEntity(gun);
        });

        await pair.CleanReturnAsync();
    }
}
