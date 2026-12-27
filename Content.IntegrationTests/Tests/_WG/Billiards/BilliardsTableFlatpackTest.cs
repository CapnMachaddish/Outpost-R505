using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.Billiards;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Billiards;

/// <summary>The billiards table flatpacks unpack into whole tables with a full rack of cues.</summary>
[TestFixture]
public sealed class BilliardsTableFlatpackTest
{
    [Test]
    public async Task FlatpackUnpacksIntoTableWithCues()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        EntityUid flatpack = default;

        await server.WaitAssertion(() =>
        {
            // The table is three tiles wide, so give it floor on each side of the test tile.
            SetFloor(em, map, -1, 1, 0, 0);
            flatpack = Unpack(em, map, "WGBilliardsTableFlatpack");
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(flatpack), Is.True, "The flatpack is used up.");
            var tables = Find(em, "WGBilliardsTable");
            Assert.That(tables, Has.Count.EqualTo(1));
            Assert.That(Find(em, "WGBilliardsCue"), Is.Empty, "The cues come in the table's rack.");
            Assert.That(em.GetComponent<WGBilliardsCueRackComponent>(tables[0]).Cues, Is.EqualTo(8));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LargeFlatpackUnpacksIntoOneSixPieceTable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        EntityUid flatpack = default;

        await server.WaitAssertion(() =>
        {
            SetFloor(em, map, -1, 1, 0, 1);
            flatpack = Unpack(em, map, "WGBilliardsTableLargeFlatpack");
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(flatpack), Is.True, "The flatpack is used up.");

            var billiards = em.System<SharedBilliardsTableSystem>();
            var pieces = new List<EntityUid>();
            var query = em.AllEntityQueryEnumerator<WGBilliardsTableComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                Assert.That(xform.Anchored, Is.True, "Every piece should be anchored.");
                pieces.Add(uid);
            }

            Assert.That(pieces, Has.Count.EqualTo(6));
            var roots = pieces
                .Select(piece => billiards.GetRoot((piece, em.GetComponent<WGBilliardsTableComponent>(piece))))
                .Distinct()
                .ToList();
            Assert.That(roots, Has.Count.EqualTo(1), "The six pieces should make one table.");
            Assert.That(em.GetComponent<MetaDataComponent>(roots[0]).EntityPrototype?.ID,
                Is.EqualTo("CoyoteTableSnookerBottomLeft"));

            var racks = em.System<WGBilliardsCueRackSystem>();
            foreach (var piece in pieces)
            {
                Assert.That(racks.GetRack(piece)?.Owner, Is.EqualTo(roots[0]), "Every piece reaches the root's rack.");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LargeFlatpackNeedsFloorUnderItself()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        EntityUid flatpack = default;

        await server.WaitAssertion(() =>
        {
            SetFloor(em, map, -1, 1, 0, 1);
            em.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero, Robust.Shared.Map.Tile.Empty);

            var coords = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
            var user = em.SpawnAttachedTo(null, coords);
            var tool = em.SpawnAttachedTo("Multitool", coords);
            flatpack = em.SpawnAttachedTo("WGBilliardsTableLargeFlatpack", coords);
            em.EventBus.RaiseLocalEvent(flatpack, new InteractUsingEvent(user, tool, flatpack, coords));
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(flatpack), Is.False, "The flatpack unpacked with no floor under its middle.");
            Assert.That(em.Count<WGBilliardsTableComponent>(), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    private static void SetFloor(IEntityManager em, TestMapData map, int left, int right, int bottom, int top)
    {
        var maps = em.System<SharedMapSystem>();
        for (var x = left; x <= right; x++)
        {
            for (var y = bottom; y <= top; y++)
            {
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }
        }
    }

    private static EntityUid Unpack(IEntityManager em, TestMapData map, string id)
    {
        var coords = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
        var user = em.SpawnAttachedTo(null, coords);
        var tool = em.SpawnAttachedTo("Multitool", coords);
        var flatpack = em.SpawnAttachedTo(id, coords);
        var ev = new InteractUsingEvent(user, tool, flatpack, coords);
        em.EventBus.RaiseLocalEvent(flatpack, ev);
        Assert.That(ev.Handled, Is.True);
        return flatpack;
    }

    private static List<EntityUid> Find(IEntityManager em, string id)
    {
        var found = new List<EntityUid>();
        var query = em.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            if (meta.EntityPrototype?.ID == id)
                found.Add(uid);
        }

        return found;
    }
}
