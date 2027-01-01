using System.Linq;
using Content.Shared.Damage;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Client.Timing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenoarch;

/// <summary>An artifact whose graph names a node that isn't there, as on a client that hasn't received every node yet.</summary>
[TestFixture]
[TestOf(typeof(SharedXenoArtifactSystem))]
public sealed class XenoArtifactMissingNodeTest
{
    private const string ArtifactProto = "WGMissingNodeTestArtifact";
    private const string NodeProto = "WGMissingNodeTestNode";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGMissingNodeTestArtifact
  components:
  - type: Damageable
  - type: XenoArtifact
    isGenerationRequired: false

- type: entity
  id: WGMissingNodeTestNode
  components:
  - type: XenoArtifactNode
    maxDurability: 3
  - type: XATDamageThresholdReached
    typesNeeded:
      Blunt: 50
";

    /// <summary>Damage that arrives with server state is passed to the nodes of a half-received artifact without an exception.</summary>
    [Test]
    public async Task DamageWhileApplyingStateTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var entMan = client.EntMan;

        await client.WaitAssertion(() =>
        {
            var (artifact, _, _) = SpawnWithMissingMiddle(entMan);
            var ev = new DamageChangedEvent(entMan.GetComponent<DamageableComponent>(artifact), null, false, null);

            using (client.ResolveDependency<IClientGameTiming>().StartStateApplicationArea())
            {
                Assert.DoesNotThrow(() => entMan.EventBus.RaiseLocalEvent(artifact, ev), "The damage threw.");
            }

            entMan.DeleteEntity(artifact);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The graph leaves the missing node out, and an unlocked node before it still counts as having a successor.</summary>
    [Test]
    public async Task GraphLeavesOutMissingNodeTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var (artifact, first, last) = SpawnWithMissingMiddle(entMan);
            var system = entMan.System<SharedXenoArtifactSystem>();

            Assert.Multiple(() =>
            {
                Assert.That(system.GetSuccessorNodes(artifact.Owner, first).Select(node => node.Owner), Is.EquivalentTo(new[] { last.Owner }),
                    "The successors aren't the one node that is there.");
                Assert.That(system.GetPredecessorNodes(artifact.Owner, last).Select(node => node.Owner), Is.EquivalentTo(new[] { first.Owner }),
                    "The predecessors aren't the one node that is there.");
                Assert.That(system.CanUnlockNode(first.Owner), "An unlocked node with a missing successor was taken for a final node.");
            });

            var unlocking = entMan.EnsureComponent<XenoArtifactUnlockingComponent>(artifact);
            Assert.That(system.TryGetNodeFromUnlockState((artifact, unlocking, artifact.Comp), out _), Is.False,
                "A node was unlocked with nothing triggered.");

            entMan.DeleteEntity(artifact);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Spawns an artifact with three nodes in a row, the first unlocked and the second deleted.</summary>
    private static (Entity<XenoArtifactComponent> Artifact, Entity<XenoArtifactNodeComponent> First, Entity<XenoArtifactNodeComponent> Last)
        SpawnWithMissingMiddle(IEntityManager entMan)
    {
        var system = entMan.System<SharedXenoArtifactSystem>();
        var uid = entMan.Spawn(ArtifactProto);
        var artifact = new Entity<XenoArtifactComponent>(uid, entMan.GetComponent<XenoArtifactComponent>(uid));

        Assert.That(system.AddNode(uid, NodeProto, out var first, false), "Precondition: the first node wasn't added.");
        Assert.That(system.AddNode(uid, NodeProto, out var middle, false), "Precondition: the second node wasn't added.");
        Assert.That(system.AddNode(uid, NodeProto, out var last, false), "Precondition: the third node wasn't added.");
        Assert.That(system.AddEdge(uid, first!.Value, middle!.Value, false), "Precondition: the first two aren't linked.");
        Assert.That(system.AddEdge(uid, middle.Value, last!.Value, false), "Precondition: the last two aren't linked.");
        system.SetNodeUnlocked(artifact, first.Value);

        entMan.DeleteEntity(middle.Value);
        Assert.That(system.GetAllNodeIndices(artifact).Count(), Is.EqualTo(3), "Precondition: the graph forgot the missing node.");
        Assert.That(system.TryGetNode(uid, 1, out _), Is.False, "Precondition: the second node is still there.");

        return (artifact, first.Value, last.Value);
    }
}
