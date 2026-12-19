#nullable enable
using System.Numerics;
using Content.Shared._WG.Barricades;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Barricades;

/// <summary>Barricade upgrades keep the barricade's facing on its grid (report 2009).</summary>
[TestFixture]
[TestOf(typeof(RMCUpgradeSystem))]
public sealed class BarricadeUpgradeTest
{
    /// <summary>On a ship turned off the world axes, an upgraded barricade faces the way the old one did, not crooked.</summary>
    [Test]
    public async Task UpgradeOnRotatedGridKeepsFacing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var xforms = server.System<SharedTransformSystem>();
            var grid = maps.CreateGridEntity(map.MapId);
            xforms.SetWorldPosition(grid, new Vector2(300f, 300f));
            xforms.SetWorldRotation(grid, Angle.FromDegrees(30));
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            maps.SetTile(grid, grid.Comp, new Vector2i(0, 0), new Tile(plating));

            var cade = em.SpawnAttachedTo("CMBarricadeMetal", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            xforms.SetLocalRotation(cade, Angle.FromDegrees(90));
            var target = em.GetComponent<RMCConstructionUpgradeTargetComponent>(cade);

            var upgraded = server.System<RMCUpgradeSystem>().ApplyEntityUpgrade((cade, target), "CMBarricadeBrute", cade, "");
            Assert.That(upgraded, Is.Not.Null);
            var xform = em.GetComponent<TransformComponent>(upgraded!.Value);
            Assert.That(xform.ParentUid, Is.EqualTo(grid.Owner));
            Assert.That(xform.LocalRotation.Degrees, Is.EqualTo(90).Within(0.01), "The upgrade keeps its facing on the grid.");
        });

        await pair.CleanReturnAsync();
    }
}
