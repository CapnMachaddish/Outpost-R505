#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.CodaSites;
using Content.Server._WG.FieldOfDreams;
using Content.Shared._WG.FieldOfDreams;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Mind;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.FieldOfDreams;

/// <summary>
/// The Field of Dreams holds whoever is sent to it, has no edge, and sends them back when their time is up; and the
/// Lighthouse sends whoever harms its keeper or its anchors there.
/// </summary>
[TestFixture]
[TestOf(typeof(WGFieldOfDreamsSystem))]
public sealed class FieldOfDreamsTest
{
    /// <summary>Its cells are hexagons four tiles across with their points up and down, every other row set two tiles across.</summary>
    [Test]
    public void CellsAreHexagons()
    {
        // The first cell's middle is at (2, 2): its points at (2, 0) and (2, 4), its upright sides at x = 0 and x = 4.
        Assert.That(WGFieldOfDreamsSystem.Centre(Vector2i.Zero), Is.EqualTo(new Vector2(2f, 2f)));
        Assert.That(WGFieldOfDreamsSystem.Centre(new Vector2i(0, 1)), Is.EqualTo(new Vector2(4f, 5f)), "The second row isn't set across.");
        Assert.That(WGFieldOfDreamsSystem.CellAt(new Vector2(2f, 2f)), Is.EqualTo(Vector2i.Zero));
        Assert.That(WGFieldOfDreamsSystem.CellAt(new Vector2(2f, 3.9f)), Is.EqualTo(Vector2i.Zero), "Its top point isn't its own.");
        Assert.That(WGFieldOfDreamsSystem.CellAt(new Vector2(0.1f, 2.9f)), Is.EqualTo(Vector2i.Zero), "Its upright side isn't its own.");
        // Beside the top point, past the slant, is the row above: the cell up and to the left, then up and to the right.
        Assert.That(WGFieldOfDreamsSystem.CellAt(new Vector2(0.5f, 3.6f)), Is.EqualTo(new Vector2i(-1, 1)));
        Assert.That(WGFieldOfDreamsSystem.CellAt(new Vector2(3.5f, 3.6f)), Is.EqualTo(new Vector2i(0, 1)));
        // And beside the bottom point is the row below.
        Assert.That(WGFieldOfDreamsSystem.CellAt(new Vector2(0.5f, 0.4f)), Is.EqualTo(new Vector2i(-1, -1)));
        Assert.That(WGFieldOfDreamsSystem.CellAt(new Vector2(3.5f, 0.4f)), Is.EqualTo(new Vector2i(0, -1)));

        // Every cell has six neighbours, each one the cell found a little way past the middle of that side.
        var sides = new[] { new Vector2(1.2f, 1.9f), new Vector2(2.4f, 0f), new Vector2(1.2f, -1.9f), new Vector2(-1.2f, -1.9f), new Vector2(-2.4f, 0f), new Vector2(-1.2f, 1.9f) };
        foreach (var cell in new[] { new Vector2i(3, 4), new Vector2i(3, 5) })
        {
            for (var side = 0; side < 6; side++)
            {
                Assert.That(WGFieldOfDreamsSystem.CellAt(WGFieldOfDreamsSystem.Centre(cell) + sides[side]),
                    Is.EqualTo(WGFieldOfDreamsSystem.Neighbour(cell, side)), $"cell {cell}, side {side}");
            }
        }
    }

    [Test]
    public async Task HoldsWrapsAndSendsBack()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var dreams = server.System<WGFieldOfDreamsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        EntityUid player = default, field = default, dropped = default;
        var home = map.GridCoords;
        var walked = 0f;

        await server.WaitAssertion(() =>
        {
            player = em.SpawnAttachedTo("MobHuman", home);
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Dreamer").Owner, player);
            Assert.That(dreams.Banish(player, TimeSpan.FromSeconds(8)), Is.True, "Nobody was taken.");
            Assert.That(dreams.Banish(player), Is.False, "Someone already there was taken again.");
            field = dreams.Field!.Value;

            var xform = em.GetComponent<TransformComponent>(player);
            Assert.That(xform.GridUid, Is.EqualTo(field), "They aren't on the Field.");
            Assert.That(em.HasComponent<WGFieldOfDreamsMapComponent>(xform.MapUid), Is.True, "The Field's map isn't marked for clients.");
            Assert.That(dreams.Open(xform.LocalPosition.Floored()), Is.True, "They were set down inside a block.");

            // A block stands on the middle of every raised cell it has room for, and nowhere else; each is one hexagon.
            var blocks = Blocks(em, field);
            Assert.That(blocks, Is.Not.Empty);
            foreach (var block in blocks)
            {
                var at = em.GetComponent<TransformComponent>(block).LocalPosition;
                var cell = WGFieldOfDreamsSystem.CellAt(at);
                Assert.That(dreams.IsRaised(cell), Is.True, "A block stands on open ground.");
                Assert.That((WGFieldOfDreamsSystem.Centre(cell) - at).Length(), Is.LessThan(0.01f), "A block is off its cell.");
                var shape = em.GetComponent<FixturesComponent>(block).Fixtures.Values.Single().Shape;
                Assert.That(((PolygonShape) shape).VertexCount, Is.EqualTo(6), "A block's collider isn't a hexagon.");
            }

            var middle = new Vector2i((WGFieldOfDreamsSystem.Margin + WGFieldOfDreamsSystem.SpanX / 2) / WGFieldOfDreamsSystem.CellWide,
                (WGFieldOfDreamsSystem.Margin + WGFieldOfDreamsSystem.SpanY / 2) / WGFieldOfDreamsSystem.RowHigh);
            var stood = blocks.Select(b => WGFieldOfDreamsSystem.CellAt(em.GetComponent<TransformComponent>(b).LocalPosition)).ToHashSet();
            for (var column = -4; column <= 4; column++)
            {
                for (var row = -4; row <= 4; row++)
                {
                    var cell = middle + new Vector2i(column, row);
                    Assert.That(stood.Contains(cell), Is.EqualTo(dreams.IsRaised(cell)), $"Cell {cell} and its block disagree.");
                }
            }

            // All the open ground is one stretch: anywhere can be walked to from anywhere, round the wrap.
            var ground = new HashSet<Vector2i>();
            for (var column = 0; column < WGFieldOfDreamsSystem.Columns; column++)
            {
                for (var row = 0; row < WGFieldOfDreamsSystem.Rows; row++)
                {
                    if (!dreams.IsRaised(new Vector2i(column, row)))
                        ground.Add(new Vector2i(column, row));
                }
            }

            Assert.That(ground.Count * 2, Is.GreaterThanOrEqualTo(WGFieldOfDreamsSystem.Columns * WGFieldOfDreamsSystem.Rows), "The Field is mostly blocks.");
            var reached = new HashSet<Vector2i> { ground.First() };
            var frontier = new Queue<Vector2i>(reached);
            while (frontier.TryDequeue(out var from))
            {
                for (var side = 0; side < 6; side++)
                {
                    var next = WGFieldOfDreamsSystem.Neighbour(from, side);
                    next = new Vector2i((next.X + WGFieldOfDreamsSystem.Columns) % WGFieldOfDreamsSystem.Columns,
                        (next.Y + WGFieldOfDreamsSystem.Rows) % WGFieldOfDreamsSystem.Rows);
                    if (ground.Contains(next) && reached.Add(next))
                        frontier.Enqueue(next);
                }
            }

            Assert.That(reached.Count, Is.EqualTo(ground.Count), "Some of the Field's ground is cut off from the rest.");

            // It is planted: trees of more than one kind, and undergrowth.
            var planted = em.EntityQuery<TransformComponent, MetaDataComponent>()
                .Where(e => e.Item1.ParentUid == field).Select(e => e.Item2.EntityPrototype?.ID ?? string.Empty).ToList();
            Assert.That(planted.Where(id => id.StartsWith("WGDreamTree")).Distinct().Count(), Is.GreaterThanOrEqualTo(3), "Its trees are all of a kind.");
            Assert.That(planted.Count(id => id is "WGDreamTuft" or "WGDreamReed" or "WGDreamFlowers" or "WGDreamMoss" or "WGDreamFern"),
                Is.GreaterThan(40), "It has hardly any undergrowth.");

            // Nothing is planted on a block, or up against the front of one.
            foreach (var (xf, meta) in em.EntityQuery<TransformComponent, MetaDataComponent>())
            {
                var id = meta.EntityPrototype?.ID ?? string.Empty;
                if (xf.ParentUid != field || !id.StartsWith("WGDream") || id.StartsWith("WGDreamHex") || id is "WGDreamWatcher" or "WGDreamExit" or "WGDreamDoor")
                    continue;

                var cell = WGFieldOfDreamsSystem.CellAt(xf.LocalPosition);
                Assert.That(dreams.IsRaised(cell), Is.False, $"{id} stands on a block.");
                if (id.StartsWith("WGDreamTree"))
                {
                    Assert.That(dreams.IsRaised(WGFieldOfDreamsSystem.Neighbour(cell, 0)) || dreams.IsRaised(WGFieldOfDreamsSystem.Neighbour(cell, 5)),
                        Is.False, "A tree stands up against the front of a block.");
                }
                else if (!id.StartsWith("WGDreamGlow") && !id.StartsWith("WGDreamGround") && id != "WGDreamSapling" && id != "WGFieldOfDreamsBiomeSource")
                {
                    Assert.That(dreams.Blocked(xf.LocalPosition + new Vector2(0f, 0.5f)) || dreams.Blocked(xf.LocalPosition - new Vector2(0f, 0.5f)),
                        Is.False, $"{id} runs under a block.");
                }
            }

            // Walked off the east of the middle: they are set down on the west of it, on the same row, where the
            // ground is the same.
            for (var y = WGFieldOfDreamsSystem.Margin; y < WGFieldOfDreamsSystem.Margin + WGFieldOfDreamsSystem.SpanY; y++)
            {
                if (!dreams.Open(new Vector2i(WGFieldOfDreamsSystem.Margin, y)))
                    continue;

                walked = y + 0.5f;
                Assert.That(dreams.Open(new Vector2i(WGFieldOfDreamsSystem.Margin + WGFieldOfDreamsSystem.SpanX, y)), Is.True,
                    "The far side of the wrap isn't the same ground.");
                break;
            }

            var past = new Vector2(WGFieldOfDreamsSystem.Margin + WGFieldOfDreamsSystem.SpanX + 0.5f, walked);
            xforms.SetLocalPosition(player, past);
            // And something dropped out there, past the seam.
            dropped = em.SpawnAttachedTo("Crowbar", new EntityCoordinates(field, past));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var at = em.GetComponent<TransformComponent>(player).LocalPosition;
            Assert.That(at.X, Is.EqualTo(WGFieldOfDreamsSystem.Margin + 0.5f).Within(0.01f), "The Field has an edge.");
            Assert.That(at.Y, Is.EqualTo(walked).Within(0.01f));
            // Nothing there can be broken: a block has nothing to damage, and still stands after a blow.
            var block = Blocks(em, field).First();
            Assert.That(em.HasComponent<DamageableComponent>(block), Is.False, "A block of the Field can be damaged.");
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(block, new DamageSpecifier(blunt, 5000), true);
            Assert.That(em.Deleted(block), Is.False, "A block of the Field was broken.");
        });

        // Held for now.
        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dreams.IsDreaming(player), Is.True, "They were let go early.");
            Assert.That(em.GetComponent<WGDreamerComponent>(player).Door, Is.Not.Null, "No door opened before their time was up.");
            Assert.That(em.GetComponent<TransformComponent>(dropped).LocalPosition.X, Is.EqualTo(WGFieldOfDreamsSystem.Margin + 0.5f).Within(0.1f),
                "Something dropped past the seam was left where nobody can reach it.");
        });

        // Then sent back: with no Central on a test map, to where they were taken from.
        await pair.RunSeconds(6f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dreams.IsDreaming(player), Is.False, "They were never let go.");
            var xform = em.GetComponent<TransformComponent>(player);
            Assert.That(xform.MapUid, Is.EqualTo(map.MapUid), "They didn't come back.");
            Assert.That((xforms.GetWorldPosition(xform) - xforms.ToMapCoordinates(home).Position).Length(), Is.LessThan(1f));
            Assert.That(dreams.Release(player), Is.False, "Someone who isn't held was woken.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever finds the way out is let out early, once they have been there long enough; and it moves.</summary>
    [Test]
    public async Task TheWayOutLetsOutEarly()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var dreams = server.System<WGFieldOfDreamsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        EntityUid player = default, exit = default;
        Vector2 stood = default, set = default;

        await server.WaitAssertion(() =>
        {
            player = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Dreamer").Owner, player);
            dreams.MinStay = TimeSpan.FromSeconds(6);
            Assert.That(dreams.Banish(player, TimeSpan.FromMinutes(5)), Is.True);
            set = em.GetComponent<TransformComponent>(player).LocalPosition;
            exit = dreams.WayOutEntity!.Value;
            stood = em.GetComponent<TransformComponent>(exit).LocalPosition;
        });

        // Set down on open ground, they stay where they were put: nothing there pushes them about. Meanwhile the
        // banner over the Field is in words, never the Fluent keys its biome holds.
        var client = pair.Client;
        var banners = new HashSet<string>();
        for (var i = 0; i < 6; i++)
        {
            await pair.RunSeconds(0.5f);
            await client.WaitPost(() =>
            {
                if (client.ResolveDependency<Robust.Client.Graphics.IOverlayManager>()
                        .TryGetOverlay<Content.Client._Crescent.SpaceBiomes.SpaceBiomeTextOverlay>(out var overlay)
                    && overlay.Text is { Length: > 0 } text)
                {
                    banners.Add(text);
                    banners.Add(overlay.TextDescription ?? string.Empty);
                }
            });
        }

        Assert.That(banners, Does.Contain("Field of Dreams"), "The Field's banner was never shown.");
        Assert.That(banners.Where(b => b.StartsWith("wg-")), Is.Empty, "The Field's banner shows a Fluent key.");

        await server.WaitAssertion(() =>
        {
            Assert.That((em.GetComponent<TransformComponent>(player).LocalPosition - set).Length(), Is.LessThan(0.2f),
                "Someone standing still in the Field was moved.");
            // Straight to it: too soon.
            xforms.SetCoordinates(player, em.GetComponent<TransformComponent>(exit).Coordinates);
        });
        await pair.RunSeconds(1.5f);
        await server.WaitAssertion(() => Assert.That(dreams.IsDreaming(player), Is.True, "The way out took someone who had only just arrived."));

        await pair.RunSeconds(4f);
        await server.WaitAssertion(() =>
        {
            Assert.That(dreams.IsDreaming(player), Is.False, "Standing at the way out, they were never let out.");
            Assert.That(em.GetComponent<TransformComponent>(player).MapUid, Is.EqualTo(map.MapUid));
            Assert.That(em.GetComponent<TransformComponent>(exit).LocalPosition, Is.Not.EqualTo(stood), "The way out stayed where it was found.");
            dreams.MinStay = TimeSpan.FromSeconds(45);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Harming the keeper, or putting a tool to the Lighthouse's anchor, sends the player to the Field; the anchor stays where it is.</summary>
    [Test]
    public async Task LighthouseRulesSendOffendersToTheField()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var dreams = server.System<WGFieldOfDreamsSystem>();
        var damage = server.System<DamageableSystem>();
        EntityUid lighthouse = default, keeper = default, anchor = default, player = default;

        await server.WaitPost(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, new ResPath("/Maps/_WG/CodaSites/lighthouse.yml"),
                out var grid), Is.True);
            lighthouse = grid!.Value.Owner;
            server.System<WGCodaSiteSystem>().PrepareLighthouse(lighthouse);
        });
        await pair.RunSeconds(2f);

        await server.WaitAssertion(() =>
        {
            keeper = Find<WGLighthouseKeeperComponent>(em, lighthouse);
            anchor = Find<WGLighthouseWardComponent>(em, lighthouse);
            Assert.That(keeper, Is.Not.EqualTo(EntityUid.Invalid), "The Lighthouse has no keeper.");
            Assert.That(anchor, Is.Not.EqualTo(EntityUid.Invalid), "The Lighthouse has nothing warded.");
            Assert.That(em.EntityQuery<WGLighthouseWardComponent, TransformComponent>().Count(e => e.Item2.GridUid == lighthouse),
                Is.GreaterThanOrEqualTo(3), "Its anchors and its stabiliser should all be warded.");

            player = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(keeper).Coordinates);
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Thief").Owner, player);

            // A blow at the keeper: the first is taken for a slip, and answered with a word.
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            damage.TryChangeDamage(keeper, new DamageSpecifier(blunt, 10), origin: player);
            Assert.That(dreams.IsDreaming(player), Is.False, "A first blow should only be warned.");
        });
        await pair.RunSeconds(4f);

        await server.WaitAssertion(() =>
        {
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            damage.TryChangeDamage(keeper, new DamageSpecifier(blunt, 10), origin: player);
            Assert.That(dreams.IsDreaming(player), Is.True, "Harming the keeper a second time went unanswered.");
            Assert.That(em.GetComponent<DamageableComponent>(keeper).TotalDamage.Float(), Is.Zero, "The keeper was hurt.");

            // Woken, and back for the anchor.
            dreams.Release(player);
            Assert.That(dreams.IsDreaming(player), Is.False);
            server.System<SharedTransformSystem>().SetCoordinates(player, em.GetComponent<TransformComponent>(anchor).Coordinates);
            damage.TryChangeDamage(anchor, new DamageSpecifier(blunt, 50), origin: player);
            Assert.That(dreams.IsDreaming(player), Is.True, "Harming the anchor went unanswered.");
            Assert.That(em.GetComponent<DamageableComponent>(anchor).TotalDamage.Float(), Is.Zero, "The anchor was damaged.");
            Assert.That(em.GetComponent<TransformComponent>(anchor).Anchored, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The raised blocks standing on the Field.</summary>
    private static List<EntityUid> Blocks(IEntityManager em, EntityUid field)
    {
        return em.EntityQuery<TransformComponent, MetaDataComponent>()
            .Where(e => e.Item1.ParentUid == field && (e.Item2.EntityPrototype?.ID.StartsWith("WGDreamHex") ?? false))
            .Select(e => e.Item1.Owner).ToList();
    }

    private static EntityUid Find<T>(IEntityManager em, EntityUid grid) where T : IComponent
    {
        var query = em.EntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                return uid;
        }

        return EntityUid.Invalid;
    }
}
