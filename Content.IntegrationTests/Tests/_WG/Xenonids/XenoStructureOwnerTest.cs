#nullable enable
using Content.Shared._WG.Xenonids.Construction;
using Content.Shared._WG.Xenonids.Designer;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>What a xeno built outlives it, and must not keep networking a reference to it.</summary>
[TestFixture]
public sealed class XenoStructureOwnerTest
{
    /// <summary>A design node forgets its designer once the designer is deleted, as when it evolves.</summary>
    [Test]
    public async Task DesignNodeForgetsDeletedDesigner()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var designer = entMan.SpawnAttachedTo("CMXenoHivelordDesigner", map.GridCoords);
            var other = entMan.SpawnAttachedTo("CMXenoHivelordDesigner", map.GridCoords);
            var node = entMan.SpawnAttachedTo("DesignNodeConstructWall", map.GridCoords);
            var otherNode = entMan.SpawnAttachedTo("DesignNodeConstructWall", map.GridCoords);
            var nodeComp = entMan.GetComponent<DesignNodeComponent>(node);
            var otherComp = entMan.GetComponent<DesignNodeComponent>(otherNode);
#pragma warning disable RA0002
            nodeComp.BoundXeno = designer;
            otherComp.BoundXeno = other;
            entMan.GetComponent<DesignerStrainComponent>(designer).DesignNodes.Add(node);
            entMan.GetComponent<DesignerStrainComponent>(other).DesignNodes.Add(otherNode);
#pragma warning restore RA0002

            entMan.DeleteEntity(designer);

            Assert.That(entMan.EntityExists(node), "The node should outlive its designer.");
            Assert.That(nodeComp.BoundXeno, Is.Null, "The node still points at the deleted designer.");
            Assert.That(otherComp.BoundXeno, Is.EqualTo(other), "Another designer's node lost its owner.");

            entMan.DeleteEntity(node);
            entMan.DeleteEntity(otherNode);
            entMan.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A structure with a build limit forgets its builder once the builder is deleted.</summary>
    [Test]
    public async Task LimitedStructureForgetsDeletedBuilder()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var builder = entMan.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            var wall = entMan.SpawnAttachedTo("WallXenoResinReflective", map.GridCoords);
            var limited = entMan.GetComponent<XenoSecretionLimitedComponent>(wall);
#pragma warning disable RA0002
            limited.Xeno = builder;
            entMan.EnsureComponent<XenoSecretionListComponent>(builder).Built["WallXenoResinReflective"] = [entMan.GetNetEntity(wall)];
#pragma warning restore RA0002

            entMan.DeleteEntity(builder);

            Assert.That(entMan.EntityExists(wall), "The wall should outlive its builder.");
            Assert.That(limited.Xeno, Is.Null, "The wall still points at the deleted builder.");

            entMan.DeleteEntity(wall);
        });

        await pair.CleanReturnAsync();
    }
}
