#nullable enable
using System.Numerics;
using System.Reflection;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.CCVar;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.ShipCombat;

/// <summary>A wall that outlasts a ship collision shields what is behind it, and one that breaks doesn't (reports 2341 and 2357).</summary>
[TestFixture]
[TestOf(typeof(ShuttleSystem))]
public sealed class WGImpactWallShieldTest
{
    private const string Wall = "WGTestImpactWall";
    private const string WeakWall = "WGTestImpactWallWeak";
    private const string Airlock = "WGTestImpactAirlock";
    private const string Diagonal = "WGTestImpactWallDiagonal";

    /// <summary>The impact lands on this tile, pushing the hull down, toward lower Y.</summary>
    private static readonly Vector2i Contact = new(3, 6);

    private static readonly Vector2i Between = new(3, 5);
    private static readonly Vector2i Behind = new(3, 3);

    /// <summary>On the hull's outer face, level with the contact.</summary>
    private static readonly Vector2i Beside = new(5, 6);

    // No damage modifiers, so the damage taken is the energy that arrived.
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestImpactWall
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
  - type: Damageable
    damageContainer: StructuralInorganic

- type: entity
  parent: WGTestImpactWall
  id: WGTestImpactWallWeak
  components:
  - type: Destructible
    thresholds:
    - trigger:
        !type:DamageTrigger
        damage: 1
      behaviors:
      - !type:DoActsBehavior
        acts: [ ""Destruction"" ]

- type: entity
  parent: WGTestImpactWall
  id: WGTestImpactAirlock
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
  parent: WGTestImpactWall
  id: WGTestImpactWallDiagonal
  components:
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PolygonShape
          vertices:
          - ""-0.5,-0.5""
          - ""0.5,0.5""
          - ""0.5,-0.5""
        mask:
        - FullTileMask
        layer:
        - WallLayer
";

    [TestCase(null, false)]
    [TestCase(Wall, true)]
    [TestCase(WeakWall, false)]
    [TestCase(Airlock, true)]
    [TestCase(Diagonal, false)]
    public Task StandingWallShieldsWhatIsBehindIt(string? between, bool shielded)
    {
        return Impact(between, Between, Behind, new Vector2(0f, -1f), Vector2.Zero, shielded);
    }

    /// <summary>
    /// A hull the collision doesn't slow has no push. How the hulls met tells its outer face from what is behind it then,
    /// and with neither known nothing is shielded.
    /// </summary>
    [TestCase(false, -1f, true)]
    [TestCase(true, -1f, false)]
    [TestCase(true, 0f, false)]
    public Task HullWithoutAPush(bool onFace, float met, bool shielded)
    {
        return Impact(Wall, Contact, onFace ? Beside : Behind, new Vector2(float.NaN, float.NaN), new Vector2(0f, met), shielded);
    }

    private static async Task Impact(string? cover, Vector2i coverTile, Vector2i victimTile, Vector2 push, Vector2 met, bool shielded)
    {
        const float energy = 1e7f;
        const float radius = 4f;

        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid grid = map.Grid;
        var tileBreak = server.CfgMan.GetCVar(CCVars.TileBreakEnergyMultiplier);

        await server.WaitPost(() =>
        {
            // The floor stays, so the hull doesn't come apart under the parts being measured.
            server.CfgMan.SetCVar(CCVars.TileBreakEnergyMultiplier, 1e12f);
            Drydock.DrydockTest.SetFloor(pair, grid, 7);
        });

        try
        {
            await server.WaitAssertion(() =>
            {
                var victim = Drydock.DrydockTest.SpawnAnchored(pair, grid, Wall, victimTile);
                if (cover != null)
                    Drydock.DrydockTest.SpawnAnchored(pair, grid, cover, coverTile);

                typeof(ShuttleSystem).GetField("_wgPush", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(server.System<ShuttleSystem>(), met);
                var process = typeof(ShuttleSystem).GetMethod("ProcessImpactZone", BindingFlags.Instance | BindingFlags.NonPublic)!;
                process.Invoke(server.System<ShuttleSystem>(),
                    new object[] { grid, em.GetComponent<MapGridComponent>(grid), Contact, energy, push, radius });

                var falloff = 1f - (Contact - victimTile).Length / (radius + 1f);
                var full = energy * falloff * server.CfgMan.GetCVar(CCVars.ImpactDamageMultiplier)
                    * (1f + server.CfgMan.GetCVar(CCVars.ImpactStructuralDamage));
                var expected = shielded ? full * server.CfgMan.GetCVar(ShipCombatCVars.ImpactWallShare) : full;
                Assert.That(em.GetComponent<DamageableComponent>(victim).TotalDamage.Float(), Is.EqualTo(expected).Within(0.1f));
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.TileBreakEnergyMultiplier, tileBreak));
        }

        await pair.CleanReturnAsync();
    }
}
