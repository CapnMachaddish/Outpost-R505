#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server.Damage.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._WG.CCVar;
using Content.Shared.Damage;
using Content.Shared.Explosion;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Explosion;

/// <summary>
/// A wall that outlasts an explosion covers whoever leans on its far side, one that breaks doesn't, and the blast never
/// goes past a tile whose strongest blocker it can't break.
/// </summary>
[TestFixture]
[TestOf(typeof(ExplosionSystem))]
public sealed class ExplosionWallCoverTest
{
    private const string Wall = "WGTestBlastWall";
    private const string WeakWall = "WGTestBlastWallWeak";
    private const string Body = "WGTestBlastBody";
    private const string Airlock = "WGTestBlastAirlock";
    private const string Type = "Default";

    private static readonly Vector2 WallPos = new(0.5f, 0.5f);

    /// <summary>East of the wall and just into its tile, its middle on the next one.</summary>
    private static readonly Vector2 Behind = new(1.34f, 0.5f);

    /// <summary>West of the wall and just into its tile.</summary>
    private static readonly Vector2 InFront = new(-0.34f, 0.5f);

    // Nothing resists, so the damage taken is the blast that arrived. The body is static, so no blast moves it.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestBlastBody
  components:
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-0.35,-0.35,0.35,0.35""
        layer:
        - MidImpassable
  - type: Damageable
    damageContainer: StructuralInorganic

- type: entity
  parent: WGTestBlastWall
  id: WGTestBlastAirlock
  components:
  - type: Door
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-0.49,-0.49,0.49,0.49""
        mask:
        - FullTileMask
        layer:
        - AirlockLayer

- type: entity
  id: WGTestBlastWall
  components:
  - type: Transform
    anchored: true
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-0.5,-0.5,0.5,0.5""
        mask:
        - FullTileMask
        layer:
        - WallLayer
  - type: Airtight
  - type: Damageable
    damageContainer: StructuralInorganic

- type: entity
  parent: WGTestBlastWall
  id: WGTestBlastWallWeak
  components:
  - type: Destructible
    thresholds:
    - trigger:
        !type:DamageTrigger
        damage: 1
      behaviors:
      - !type:DoActsBehavior
        acts: [ ""Destruction"" ]
";

    /// <summary>
    /// A blast of 10 on the tile west of the wall and on the wall's own, which goes no further. The share is all that
    /// reaches behind a standing wall; with no wall, a broken one or the cover turned off it is the whole of it.
    /// </summary>
    [TestCase(null, 0.1f, 1f)]
    [TestCase(Wall, 0.1f, 0.1f)]
    [TestCase(Wall, 0f, 0f)]
    [TestCase(Wall, 1f, 1f)]
    [TestCase(WeakWall, 0.1f, 1f)]
    public async Task StandingWallCoversWhoLeansOnIt(string? wall, float share, float expected)
    {
        await WithGrid(share, async (pair, grid) =>
        {
            var em = pair.Server.EntMan;
            EntityUid behind = default, inFront = default;
            await pair.Server.WaitPost(() =>
            {
                if (wall != null)
                    em.SpawnAttachedTo(wall, new EntityCoordinates(grid, WallPos));
                behind = em.SpawnAttachedTo(Body, new EntityCoordinates(grid, Behind));
                inFront = em.SpawnAttachedTo(Body, new EntityCoordinates(grid, InFront));
                Explode(pair, grid, 60f);
            });
            await pair.RunTicksSync(10);

            await pair.Server.WaitAssertion(() => Assert.Multiple(() =>
            {
                Assert.That(Damage(em, behind), Is.EqualTo(Full(pair, 10f) * expected).Within(0.5f), "behind the wall");
                Assert.That(Damage(em, inFront), Is.EqualTo(Full(pair, 10f)).Within(0.5f), "on the blast's side of the wall");
            }));
        });
    }

    /// <summary>A blast big enough to come round the side of a lone wall hits who is behind it there, in full.</summary>
    [Test]
    public async Task BlastRoundTheSideStillHits()
    {
        await WithGrid(0.1f, async (pair, grid) =>
        {
            var em = pair.Server.EntMan;
            EntityUid behind = default;
            await pair.Server.WaitPost(() =>
            {
                em.SpawnAttachedTo(Wall, new EntityCoordinates(grid, WallPos));
                behind = em.SpawnAttachedTo(Body, new EntityCoordinates(grid, Behind));
                Explode(pair, grid, 1500f);
            });
            await pair.RunTicksSync(60);

            await pair.Server.WaitAssertion(() =>
                Assert.That(Damage(em, behind), Is.EqualTo(Full(pair, 10f)).Within(0.5f), "The wall left only the share, though the blast reached the tile behind it."));
        });
    }

    /// <summary>Bullet-sized blasts, which skip the queue, follow the same rule, in front of a wall and on its face.</summary>
    [TestCase(null, -0.5f, 1f)]
    [TestCase(Wall, -0.5f, 0.1f)]
    [TestCase(Wall, 0.05f, 0.1f)]
    [TestCase(Airlock, -0.5f, 0.1f)]
    public async Task BulletSizedBlastIsCoveredToo(string? wall, float burst, float expected)
    {
        await WithGrid(0.1f, async (pair, grid) =>
        {
            var em = pair.Server.EntMan;
            EntityUid behind = default, inFront = default;
            await pair.Server.WaitPost(() =>
            {
                if (wall != null)
                    em.SpawnAttachedTo(wall, new EntityCoordinates(grid, WallPos));
                behind = em.SpawnAttachedTo(Body, new EntityCoordinates(grid, Behind));
                inFront = em.SpawnAttachedTo(Body, new EntityCoordinates(grid, InFront));
                var bomb = em.SpawnAttachedTo(null, new EntityCoordinates(grid, new Vector2(burst, 0.5f)));
                em.System<ExplosionSystem>().QueueExplosion(bomb, Type, 5f, 1f, 1f, tileBreakScale: 0f);
                em.DeleteEntity(bomb);
            });
            await pair.RunTicksSync(5);

            await pair.Server.WaitAssertion(() => Assert.Multiple(() =>
            {
                Assert.That(Damage(em, behind), Is.EqualTo(Full(pair, 1f) * expected).Within(0.2f), "behind the wall");
                Assert.That(Damage(em, inFront), Is.EqualTo(Full(pair, 1f)).Within(0.2f), "on the blast's side of the wall");
            }));
        });
    }

    /// <summary>
    /// The way into a sealed cell is barred by a blocker the blast can't break: a strong one sharing its tile with a weak
    /// one, listed in either order, or one in godmode. One it can break lets it in, a fan on the same tile or not, and so
    /// does one whose godmode was taken off.
    /// </summary>
    [TestCase(Wall, WeakWall, false, false)]
    [TestCase(WeakWall, Wall, false, false)]
    [TestCase(WeakWall, null, true, false)]
    [TestCase(WeakWall, null, false, true)]
    [TestCase(WeakWall, "AtmosDeviceFanTiny", false, true)]
    [TestCase("AtmosDeviceFanTiny", WeakWall, false, true)]
    [TestCase(WeakWall, null, true, true, true)]
    public async Task BlastStopsAtTheStrongestBlocker(string first, string? second, bool godmode, bool enters, bool takenOff = false)
    {
        await WithGrid(0.1f, async (pair, grid) =>
        {
            var em = pair.Server.EntMan;
            EntityUid inside = default;
            await pair.Server.WaitPost(() =>
            {
                for (var x = 0; x <= 2; x++)
                {
                    for (var y = -1; y <= 1; y++)
                    {
                        if ((x, y) is not ((0, 0) or (1, 0)))
                            em.SpawnAttachedTo(Wall, new EntityCoordinates(grid, new Vector2(x + 0.5f, y + 0.5f)));
                    }
                }

                var blocker = em.SpawnAttachedTo(first, new EntityCoordinates(grid, WallPos));
                if (second != null)
                    em.SpawnAttachedTo(second, new EntityCoordinates(grid, WallPos));
                if (godmode)
                    em.System<GodmodeSystem>().EnableGodmode(blocker);
                if (takenOff)
                    em.System<GodmodeSystem>().DisableGodmode(blocker);

                inside = em.SpawnAttachedTo(Body, new EntityCoordinates(grid, new Vector2(1.5f, 0.5f)));
                Explode(pair, grid, 1500f);
            });
            await pair.RunTicksSync(60);

            await pair.Server.WaitAssertion(() =>
                Assert.That(Damage(em, inside) > 0f, Is.EqualTo(enters), enters
                    ? "The blast broke the only thing holding it and still didn't get in."
                    : "The blast went past a blocker that was still standing."));
        });
    }

    /// <summary>Runs a test on a 9 by 9 plating grid on its own map, with the wall share set and put back.</summary>
    private static async Task WithGrid(float share, Func<Pair.TestPair, EntityUid, Task> test)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var before = server.CfgMan.GetCVar(ShipCombatCVars.ExplosionWallShare);
        EntityUid grid = default;
        MapId map = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(ShipCombatCVars.ExplosionWallShare, share);
            maps.CreateMap(out map);
            var created = maps.CreateGridEntity(map);
            grid = created.Owner;
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = -4; x <= 4; x++)
            {
                for (var y = -4; y <= 4; y++)
                    tiles.Add((new Vector2i(x, y), plating));
            }

            maps.SetTiles(grid, created.Comp, tiles);
        });

        try
        {
            await test(pair, grid);
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(ShipCombatCVars.ExplosionWallShare, before);
                maps.DeleteMap(map);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Sets off a blast in the middle of the tile west of the wall, at most 10 on a tile, that breaks no floor.</summary>
    private static void Explode(Pair.TestPair pair, EntityUid grid, float total)
    {
        var em = pair.Server.EntMan;
        var epicenter = em.System<SharedTransformSystem>().ToMapCoordinates(new EntityCoordinates(grid, new Vector2(-0.5f, 0.5f)));
        em.System<ExplosionSystem>().QueueExplosion(epicenter, Type, total, 10f, 10f, null, tileBreakScale: 0f);
    }

    /// <summary>The damage a tile's full intensity does to a test body.</summary>
    private static float Full(Pair.TestPair pair, float intensity)
    {
        var damageable = pair.Server.System<DamageableSystem>();
        return pair.Server.ProtoMan.Index<ExplosionPrototype>(Type).DamagePerIntensity.GetTotal().Float() * intensity
               * damageable.UniversalExplosionDamageModifier * damageable.UniversalAllDamageModifier;
    }

    private static float Damage(IEntityManager em, EntityUid uid)
    {
        return em.GetComponent<DamageableComponent>(uid).TotalDamage.Float();
    }
}
