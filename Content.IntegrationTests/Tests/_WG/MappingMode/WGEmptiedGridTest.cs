#nullable enable
using System.Numerics;
using Content.Server.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.MappingMode;

/// <summary>Outside mapping mode too, a grid losing its last tile goes without whoever was on it.</summary>
[TestFixture]
public sealed class WGEmptiedGridTest
{
    [Test]
    public async Task EmptiedGridLeavesItsCrew()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var minds = server.System<MindSystem>();
        var transform = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var built = maps.CreateGridEntity(map.MapId);
            transform.SetWorldPosition(built.Owner, new Vector2(20f, 20f));
            maps.SetTile(built.Owner, built.Comp, Vector2i.Zero, new Tile(1));

            var crew = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(built.Owner, new Vector2(0.5f, 0.5f)));
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind.Owner, crew, mind: mind.Comp);

            maps.SetTile(built.Owner, built.Comp, Vector2i.Zero, Tile.Empty);

            Assert.That(entMan.Deleted(built.Owner), Is.True, "Precondition: the engine deleted the emptied grid.");
            Assert.That(entMan.Deleted(crew), Is.False, "Whoever was aboard was deleted with the emptied grid.");
            Assert.That(entMan.GetComponent<TransformComponent>(crew).MapUid, Is.EqualTo(map.MapUid));
        });

        await pair.CleanReturnAsync();
    }
}
