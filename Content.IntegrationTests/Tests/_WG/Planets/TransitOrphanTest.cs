#nullable enable
using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Shared._CE.ZLevels.Core.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>A falling set whose lead grid is destroyed carries on with what is left of it.</summary>
[TestFixture]
public sealed class TransitOrphanTest
{
    /// <summary>A piece broken off a falling hull, with someone on it, outlives the hull instead of going with the gap.</summary>
    [Test]
    public async Task DestroyedLeadLeavesTheRestFalling()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var levels = server.System<CEZLevelsSystem>();
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();

        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var hull = EntityUid.Invalid;
        var piece = EntityUid.Invalid;
        var aboard = EntityUid.Invalid;
        var gap = EntityUid.Invalid;

        // In one post, so no gravity check can move the hull before the piece is beside it.
        await server.WaitAssertion(() =>
        {
            var air = entMan.GetComponent<MapComponent>(layers[1]).MapId;
            var lead = maps.CreateGridEntity(air);
            maps.SetTile(lead.Owner, lead.Comp, Vector2i.Zero, new Tile(1));
            hull = lead.Owner;

            Assert.That(levels.TryEnterTransit((hull, lead.Comp), 0.9f), Is.True, "Precondition: the hull never left its layer.");
            gap = entMan.GetComponent<TransformComponent>(hull).MapUid!.Value;

            var broken = maps.CreateGridEntity(entMan.GetComponent<MapComponent>(gap).MapId);
            transform.SetWorldPosition(broken.Owner, new Vector2(20f, 0f));
            maps.SetTile(broken.Owner, broken.Comp, Vector2i.Zero, new Tile(1));
            piece = broken.Owner;
            aboard = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(piece, new Vector2(0.5f, 0.5f)));

            entMan.DeleteEntity(hull);
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(piece), Is.True, "The piece was deleted with the gap.");
            Assert.That(entMan.EntityExists(aboard), Is.True, "Whoever was on the piece was deleted with the gap.");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(entMan.GetComponent<TransformComponent>(piece).MapUid, Is.EqualTo(gap));
                Assert.That(entMan.GetComponent<CEZTransitMapComponent>(gap).PrimaryGrid, Is.EqualTo(piece),
                    "Nothing drives the gap, so the piece would hang there.");
            }
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }
}
