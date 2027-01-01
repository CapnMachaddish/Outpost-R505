#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Construction;

/// <summary>A blueprint is drawn where the finished structure will be, so a wall light's isn't across the tile from its wall (report 2653).</summary>
[TestFixture]
public sealed class GhostOffsetTest
{
    [Test]
    public async Task BlueprintsFollowSpritesDrawnATileAway()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var client = pair.Client;
        var protos = server.ProtoMan;
        var results = new List<(string Recipe, string Entity)>();

        // Only the server knows what a graph node makes, and only the client knows its sprite.
        await server.WaitPost(() =>
        {
            foreach (var recipe in protos.EnumeratePrototypes<ConstructionPrototype>())
            {
                if (recipe.Type == ConstructionType.Structure
                    && protos.Index<ConstructionGraphPrototype>(recipe.Graph).Nodes.TryGetValue(recipe.TargetNode, out var node)
                    && node.Entity.GetId(null, null, new GraphNodeEntityArgs(server.EntMan)) is { } made)
                {
                    results.Add((recipe.ID, made));
                }
            }
        });

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                var checkedAny = false;
                foreach (var (recipe, made) in results)
                {
                    if (!client.ProtoMan.TryIndex<EntityPrototype>(made, out var entity)
                        || !entity.TryComp<SpriteComponent>(out var sprite, client.EntMan.ComponentFactory)
                        || sprite.Offset.Length() < 1f)
                    {
                        continue;
                    }

                    checkedAny = true;
                    Assert.That(client.ProtoMan.Index<ConstructionPrototype>(recipe).GhostOffset, Is.EqualTo(sprite.Offset),
                        $"The blueprint of {recipe} isn't drawn where {made} is.");
                }

                Assert.That(checkedAny, "No recipe makes a structure drawn a tile away.");
            });
        });

        await pair.CleanReturnAsync();
    }
}