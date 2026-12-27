using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Server._WG.Shuttles.Systems;
using Content.Server.Destructible;
using Content.Shared._WG.Shuttles;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>
/// Pins the exact sweep output for a small damaged hull, across repeated sweeps that reuse their buffers.
/// </summary>
public sealed class ShipStatusSweepTest
{
    private static readonly ProtoId<DamageTypePrototype> BluntProto = "Blunt";

    [Test]
    public async Task RepeatedSweepsReportTheSameHullAndForgetHealedTiles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var maps = em.System<SharedMapSystem>();
            var status = em.System<ShipStatusSystem>();
            var damageSystem = em.System<DamageableSystem>();
            var destructible = em.System<DestructibleSystem>();

            em.DeleteEntity(map.Grid);
            var grid = maps.CreateGridEntity(map.MapId);
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 4; x++)
            for (var y = 0; y < 4; y++)
                tiles.Add((new Vector2i(x, y), new Tile(1)));
            maps.SetTiles(grid.Owner, grid.Comp, tiles);

            var console = em.SpawnAttachedTo("ComputerShuttle", At(0, 0));
            var a = em.SpawnAttachedTo("WallSolid", At(1, 1));
            var b = em.SpawnAttachedTo("WallSolid", At(2, 1));
            em.SpawnAttachedTo("WallSolid", At(3, 1));

            var blunt = server.ProtoMan.Index<DamageTypePrototype>(BluntProto);
            damageSystem.TryChangeDamage(a, new DamageSpecifier(blunt, FixedPoint2.New(100)), ignoreResistances: true);
            damageSystem.TryChangeDamage(b, new DamageSpecifier(blunt, FixedPoint2.New(150)), ignoreResistances: true);

            var capacity = destructible.DestroyedAt(a).Float();
            Assert.That(capacity, Is.GreaterThan(150f), "Both walls must survive their damage.");
            var integrityA = (capacity - Damage(a)) / capacity;
            var integrityB = (capacity - Damage(b)) / capacity;
            var expected = new[]
            {
                (new Vector2i(1, 1), (byte)(integrityA * 255f)),
                (new Vector2i(2, 1), (byte)(integrityB * 255f)),
            };

            var first = status.GetStatus(console, ShipOverlays.Damage)!;
            AssertDamage(first, expected);
            // 16 floors: 13 bare, one intact wall and the two damaged ones.
            Assert.That(first.Summary.HullIntegrity, Is.EqualTo((14f + integrityA + integrityB) / 16f).Within(0.0001f));

            var second = status.GetStatus(console, ShipOverlays.Damage)!;
            AssertDamage(second, expected);
            Assert.That(second.Summary.HullIntegrity, Is.EqualTo(first.Summary.HullIntegrity),
                "An unchanged hull must sweep identically.");

            damageSystem.SetAllDamage(a, em.GetComponent<DamageableComponent>(a), FixedPoint2.Zero);
            var healed = status.GetStatus(console, ShipOverlays.Damage)!;
            AssertDamage(healed, new[] { expected[1] });
            Assert.That(healed.Summary.HullIntegrity, Is.EqualTo((15f + integrityB) / 16f).Within(0.0001f),
                "A repaired wall must not linger from the previous sweep.");

            float Damage(EntityUid uid) => em.GetComponent<DamageableComponent>(uid).TotalDamage.Float();

            EntityCoordinates At(int x, int y) => new(grid.Owner, new Vector2(x + 0.5f, y + 0.5f));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A part bolted down after the hull's parts were listed is in the list the next periodic sweep goes by.</summary>
    [Test]
    public async Task PartBoltedDownLaterIsListed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var xforms = em.System<SharedTransformSystem>();
            var status = em.System<ShipStatusSystem>();
            var list = typeof(ShipStatusSystem).GetMethod("PartsOf", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var grid = map.Grid.Owner;
            var wall = em.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, 0.5f, 0.5f));
            var xform = em.GetComponent<TransformComponent>(wall);
            xforms.Unanchor(wall);

            Assert.That(Parts(true), Is.Zero);
            xforms.AnchorEntity((wall, xform));
            Assert.That(xform.Anchored);
            Assert.That(Parts(false), Is.EqualTo(1));

            em.DeleteEntity(wall);

            int Parts(bool relist) =>
                ((ICollection) list.Invoke(status, new object[] { grid, em.GetComponent<TransformComponent>(grid), relist })!).Count;
        });

        await pair.CleanReturnAsync();
    }

    private static void AssertDamage(ShipStatusMessage message, (Vector2i Index, byte Integrity)[] expected)
    {
        var reported = message.Tiles
            .OrderBy(t => t.Index.X).ThenBy(t => t.Index.Y)
            .Select(t => (t.Index, t.Integrity, t.Flags))
            .ToArray();
        var wanted = expected.Select(e => (e.Index, e.Integrity, ShipTileFlags.Damaged)).ToArray();

        Assert.That(reported, Is.EqualTo(wanted));
        Assert.That(message.Summary.DamagedTiles, Is.EqualTo(expected.Length));
        Assert.That(message.Summary.WorstIntegrity, Is.EqualTo(expected.Min(e => e.Integrity) / 255f));
    }
}
