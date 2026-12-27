#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._Mono.FireControl;
using Content.Server.Power.Components;
using Content.Shared._Mono.FireControl;
using Content.Shared._Mono.Weapons.Hitscan.Components;
using Content.Shared._WG.Weapons.Ranged.Systems;
using Content.Shared.Damage;
using Content.Shared.Physics;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Weapons;

/// <summary>A ship gun's beam passes through the ship it is mounted on and hits what lies beyond.</summary>
[TestFixture]
[TestOf(typeof(WGOwnHullBeamSystem))]
public sealed class ShipGunBeamOwnHullTest
{
    private const string Gun = "WeaponLaserTurretPrometheus";

    /// <summary>
    /// The line of fire is only checked as far as the cursor, and the shot can follow a moment later. Neither a cursor
    /// held short of the hull nor a ship that turned since may put the beam into the ship's own wall.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task FiredBeamSparesOwnHull(bool turned)
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;
        var transforms = em.System<SharedTransformSystem>();
        EntityUid ownWall = default;
        EntityUid targetWall = default;

        await pair.Server.WaitAssertion(() =>
        {
            ownWall = AddOwnWall(em, map);
            targetWall = AddTarget(em, map, turned ? new Vector2(-1f, 30f) : new Vector2(30f, 0f));
            var gun = em.SpawnAttachedTo(Gun, new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            em.RemoveComponent<ApcPowerReceiverComponent>(gun);
            em.RemoveComponent<FireControlRotateComponent>(gun);

            var aim = new EntityCoordinates(map.MapUid, turned ? new Vector2(-0.5f, 10f) : new Vector2(2.5f, 0.5f));
            Assert.That(em.System<FireControlSystem>().AttemptFire(gun, gun, aim, noServer: true), Is.True,
                "Precondition: the line to the cursor is clear, so the gun fires.");

            // Turns the wall that stood east of the gun into the line to the same aim point.
            if (turned)
                transforms.SetWorldRotation(map.Grid.Owner, Angle.FromDegrees(90));
        });

        await pair.RunTicksSync(15);

        await pair.Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Damaged(em, ownWall), Is.False, "The beam hit the ship it was fired from.");
            Assert.That(Damaged(em, targetWall), Is.True, "The beam never reached the target beyond the hull.");
        }));

        await pair.CleanReturnAsync();
    }

    /// <summary>Piercing and splitting beams pass through too; a reflected beam and another gun's beam still hit the hull.</summary>
    [Test]
    public async Task OnlyTheShipGunsOwnBeamPasses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var em = pair.Server.EntMan;

        await pair.Server.WaitAssertion(() =>
        {
            var ownWall = AddOwnWall(em, map);
            em.EnsureComponent<HitscanDiffractTargetComponent>(ownWall);
            var targetWall = AddTarget(em, map, new Vector2(10f, 0f));
            var mount = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
            var shipGun = em.SpawnAttachedTo(Gun, mount);
            var clearOfMount = new EntityCoordinates(map.Grid.Owner, 2.5f, 0.5f);
            var handGun = em.SpawnAttachedTo(null, clearOfMount);

            var basic = Beam(em, mount);
            em.EnsureComponent<HitscanBasicRaycastComponent>(basic).MaxDistance = 50f;
            Fire(basic, mount, Vector2.UnitX, shipGun, shipGun);
            Expect(own: false, target: true, "A plain beam");

            var piercing = Beam(em, mount);
            var ray = em.EnsureComponent<HitscanMultiRaycastComponent>(piercing);
            ray.MaxDistance = 50f;
            ray.PierceCollisionMask = CollisionGroup.None;
            Fire(piercing, mount, Vector2.UnitX, shipGun, shipGun);
            Expect(own: false, target: true, "A piercing beam");

            var splitting = Beam(em, mount);
            em.EnsureComponent<HitscanBasicRaycastComponent>(splitting).MaxDistance = 50f;
            em.EnsureComponent<HitscanDiffractComponent>(splitting);
            Fire(splitting, mount, Vector2.UnitX, shipGun, shipGun);
            Assert.That(em.IsQueuedForDeletion(splitting), Is.False, "The beam split on its own ship's window.");
            Expect(own: false, target: true, "A splitting beam");

            Fire(basic, em.GetComponent<TransformComponent>(targetWall).Coordinates, -Vector2.UnitX, shipGun, targetWall);
            Expect(own: true, target: false, "A reflected beam");

            Fire(basic, clearOfMount, Vector2.UnitX, handGun, handGun);
            Expect(own: true, target: false, "A gun that is no ship gun");

            void Fire(EntityUid beam, EntityCoordinates from, Vector2 direction, EntityUid gun, EntityUid shooter)
            {
                SetClean(ownWall);
                SetClean(targetWall);
                var shot = new HitscanTraceEvent { FromCoordinates = from, ShotDirection = direction, Gun = gun, Shooter = shooter };
                em.EventBus.RaiseLocalEvent(beam, ref shot);
            }

            void Expect(bool own, bool target, string what)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(Damaged(em, ownWall), Is.EqualTo(own), $"{what}: the gun's own ship.");
                    Assert.That(Damaged(em, targetWall), Is.EqualTo(target), $"{what}: the target beyond it.");
                });
            }

            void SetClean(EntityUid wall)
            {
                em.System<DamageableSystem>().SetAllDamage(wall, em.GetComponent<DamageableComponent>(wall), 0);
            }
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid AddOwnWall(IEntityManager em, TestMapData map)
    {
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < 6; x++)
        {
            tiles.Add((new Vector2i(x, 0), map.Tile.Tile));
        }

        em.System<SharedMapSystem>().SetTiles(map.Grid.Owner, map.Grid.Comp, tiles);
        return em.SpawnAttachedTo("WallSolid", new EntityCoordinates(map.Grid.Owner, 4.5f, 0.5f));
    }

    private static EntityUid AddTarget(IEntityManager em, TestMapData map, Vector2 position)
    {
        var maps = em.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        maps.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, map.Tile.Tile);
        em.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, position);
        return em.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
    }

    private static EntityUid Beam(IEntityManager em, EntityCoordinates from)
    {
        var beam = em.SpawnAttachedTo(null, from);
        var damage = new DamageSpecifier();
        damage.DamageDict.Add("Heat", 50);
        em.EnsureComponent<HitscanBasicDamageComponent>(beam).Damage = damage;
        return beam;
    }

    private static bool Damaged(IEntityManager em, EntityUid wall)
    {
        return em.Deleted(wall) || em.GetComponent<DamageableComponent>(wall).TotalDamage > 0;
    }
}
