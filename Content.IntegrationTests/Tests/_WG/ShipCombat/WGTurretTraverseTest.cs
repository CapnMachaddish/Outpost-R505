#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.CargoLoad;
using Content.Server._Mono.FireControl;
using Content.Server._WG.ShipCombat;
using Content.Server.Power.Components;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._Mono.FireControl;
using Content.Shared._WG.Planets;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.ShipCombat;

/// <summary>
/// A tiered ship gun turns at its turn rate and only fires once laid, and stops at the edge of its arc when following a
/// point it can't fire at. A fixed gun still fires at once.
/// </summary>
[TestFixture]
public sealed class WGTurretTraverseTest
{
    private const string Gun = "WeaponTurretL85Autocannon";

    /// <summary>Direct commands and pending shots stop below orbit, even on temporary flight maps.</summary>
    [Test]
    public async Task PlanetaryFire()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var gap = await pair.CreateTestMap();
        var em = server.EntMan;
        var fire = server.System<FireControlSystem>();

        await server.WaitAssertion(() =>
        {
            var gun = Spawn(em, map.GridCoords);
            em.RemoveComponent<FireControlRotateComponent>(gun);
            var target = new EntityCoordinates(map.MapUid, new Vector2(10, 10));
            var legacy = em.SpawnAttachedTo("ShuttleGunSvalinnMachineGun", map.GridCoords);
            var airborne = Spawn(em, gap.GridCoords);
            bool Blocked(EntityUid uid)
            {
                var ev = new AttemptShootEvent(uid, null);
                em.EventBus.RaiseLocalEvent(uid, ref ev);
                return ev.Cancelled;
            }

            Assert.That(Blocked(gun), Is.False);
            Assert.That(Blocked(legacy), Is.False);
            em.AddComponent<WGPlanetLayerComponent>(map.MapUid);
            em.AddComponent<CEZTransitMapComponent>(gap.MapUid).LowerMap = map.MapUid;
            Assert.That(fire.AttemptFire(gun, gun, target, noServer: true), Is.False);
            Assert.That(Blocked(gun), Is.True);
            Assert.That(Blocked(legacy), Is.True);
            Assert.That(Blocked(airborne), Is.True);
            Assert.That(Blocked(em.SpawnAttachedTo("WeaponTurretFlare", map.GridCoords)), Is.False);
            Assert.That(Blocked(em.SpawnAttachedTo("WGWeaponTurretMiningBeam", map.GridCoords)), Is.False);
            Assert.That(Blocked(em.SpawnAttachedTo("WeaponPistolMk58", map.GridCoords)), Is.False);
            em.AddComponent<WGOrbitLayerComponent>(map.MapUid);
            Assert.That(Blocked(gun), Is.False);
            Assert.That(fire.AttemptFire(gun, gun, target, noServer: true), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Utility commands advance the console log but leave the first warning available to the gunner.</summary>
    [Test]
    public async Task PlanetaryWarningIgnoresLogThrottle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var popups = pair.Client.System<WGCargoPopupProbeSystem>();
        var message = server.ResolveDependency<ILocalizationManager>().GetString("wg-ship-guns-below-orbit");
        await pair.Client.WaitPost(popups.Start);
        await server.WaitAssertion(() =>
        {
            var actor = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, actor);
            var console = em.SpawnAttachedTo("ComputerGunneryConsole", map.GridCoords);
            var control = em.GetComponent<FireControlConsoleComponent>(console);
            var host = em.SpawnAttachedTo(null, map.GridCoords);
            var link = em.AddComponent<FireControlServerComponent>(host);
            link.ConnectedGrid = map.Grid.Owner;
            link.Consoles.Add(console);
            control.ConnectedServer = host;
            em.AddComponent<WGPlanetLayerComponent>(map.MapUid);
            var target = em.GetNetCoordinates(new EntityCoordinates(map.Grid.Owner, new Vector2(10, 10)));
            void Command(EntityUid mount)
            {
                link.Controlled.Add(mount);
                var command = new FireControlConsoleFireMessage(new() { em.GetNetEntity(mount) }, target) { Actor = actor };
                em.EventBus.RaiseLocalEvent(console, command);
            }

            Command(em.SpawnAttachedTo("WeaponTurretFlare", map.GridCoords));
            Command(em.SpawnAttachedTo("WGWeaponTurretMiningBeam", map.GridCoords));
            Assert.That(control.NextLog, Is.Not.Null);
            Assert.That(em.HasComponent<WGPlanetFireWarningComponent>(actor), Is.False);
            var gun = Spawn(em, map.GridCoords);
            Command(gun);
            Command(gun);
        });
        await pair.RunTicksSync(30);
        await pair.Client.WaitAssertion(() => Assert.That(popups.Received.Count(text => text == message), Is.EqualTo(1)));
        await pair.Client.WaitPost(popups.Stop);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GunHoldsFireUntilLaid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var xform = em.System<SharedTransformSystem>();
        var fireControl = em.System<FireControlSystem>();

        EntityUid gun = default;
        EntityUid fixedGun = default;
        EntityCoordinates target = default;
        Angle goal = default;

        await server.WaitAssertion(() =>
        {
            gun = Spawn(em, map.GridCoords);
            fixedGun = Spawn(em, map.GridCoords);
            em.RemoveComponent<FireControlRotateComponent>(fixedGun);

            Assert.That(em.GetComponent<WGTurretTraverseComponent>(gun).TurnRate, Is.EqualTo(120f),
                "The T1 parent must give the gun its turn rate.");

            var (position, rotation) = xform.GetWorldPositionRotation(gun);
            goal = rotation + Angle.FromDegrees(90);
            target = new EntityCoordinates(map.MapUid, position + goal.ToWorldVec() * 10f);

            Assert.That(fireControl.AttemptFire(gun, gun, target, noServer: true), Is.False,
                "A gun 90 degrees off its target must hold fire.");
            Assert.That(fireControl.AttemptFire(fixedGun, fixedGun, target, noServer: true), Is.True,
                "A gun that does not rotate must fire at once.");
        });

        await pair.RunTicksSync(120);

        await server.WaitAssertion(() =>
        {
            var offset = Angle.ShortestDistance(xform.GetWorldRotation(gun), goal);
            Assert.That(Math.Abs(offset.Degrees), Is.LessThan(3), "The gun must have turned onto its target.");
            Assert.That(fireControl.AttemptFire(gun, gun, target, noServer: true), Is.True,
                "A laid gun must fire.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GunStopsAtTheEdgeOfItsFiringArc()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var xform = em.System<SharedTransformSystem>();
        var traverse = em.System<WGTurretTraverseSystem>();

        EntityUid gun = default;
        Vector2 position = default;
        var east = Angle.FromWorldVec(new Vector2(1, 0));
        var clear = east - Angle.FromDegrees(60);

        await server.WaitAssertion(() =>
        {
            // A wall one tile east of the gun blocks bearings within 45 degrees of east.
            em.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            em.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid.Owner, 1.5f, 0.5f));
            gun = Spawn(em, new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            em.GetComponent<FireControllableComponent>(gun).IgnoreLos = false;
            position = xform.GetWorldPosition(gun);

            xform.SetWorldRotation(gun, east + Angle.FromDegrees(90));
            var blocked = new EntityCoordinates(map.MapUid, position + east.ToWorldVec() * 10f);
            traverse.TryLay(gun, blocked, east.ToWorldVec());
        });

        await pair.RunTicksSync(120);

        await server.WaitAssertion(() =>
        {
            var offset = Math.Abs(Angle.ShortestDistance(xform.GetWorldRotation(gun), east).Degrees);
            Assert.That(offset, Is.InRange(40, 60), "A gun following a blocked point must stop at the edge of its arc.");

            xform.SetWorldRotation(gun, east + Angle.FromDegrees(60));
            var target = new EntityCoordinates(map.MapUid, position + clear.ToWorldVec() * 10f);
            traverse.TryLay(gun, target, clear.ToWorldVec());
        });

        await pair.RunTicksSync(120);

        await server.WaitAssertion(() =>
        {
            var offset = Math.Abs(Angle.ShortestDistance(xform.GetWorldRotation(gun), clear).Degrees);
            Assert.That(offset, Is.LessThan(3), "A gun turning onto a clear target may cross its blocked arc.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Spawns the gun without a power receiver, so it counts as powered on the bare test grid.</summary>
    private static EntityUid Spawn(IEntityManager em, EntityCoordinates coords)
    {
        var uid = em.SpawnAttachedTo(Gun, coords);
        em.RemoveComponent<ApcPowerReceiverComponent>(uid);
        em.GetComponent<FireControllableComponent>(uid).IgnoreLos = true;
        return uid;
    }
}
