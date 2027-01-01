#nullable enable
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Xenoarchaeology.Artifact;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Cooking;

/// <summary>Microwaves became ovens, which take only food, so an artifact that asks for microwaves couldn't be given any.</summary>
[TestFixture]
public sealed class MicrowaveArtifactTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestMicrowaveArtifact
  parent: BaseXenoArtifact
  components:
  - type: XenoArtifact
    isGenerationRequired: false
    effectsTable: !type:NestedSelector
      tableId: XenoArtifactEffectsDefaultTable

- type: entity
  id: WGTestMicrowaveNode
  components:
  - type: XenoArtifactNode
    maxDurability: 3
";

    private static readonly EntProtoId MicrowaveTrigger = "TriggerMicrowave";

    /// <summary>A microwave's node is triggered by using the artifact on it, but only while the microwave has power.</summary>
    [TestCase("KitchenMicrowave")]
    [TestCase("KitchenMicrowavePOI")]
    [TestCase("SyndicateMicrowave")]
    public async Task AnArtifactUsedOnAMicrowaveIsMicrowaved(string microwaveProto)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var artifacts = entMan.System<SharedXenoArtifactSystem>();
        var power = entMan.System<SharedPowerReceiverSystem>();
        var map = await pair.CreateTestMap();
        EntityUid microwave = default, artifact = default, user = default;

        void Use()
        {
            var ev = new InteractUsingEvent(user, artifact, microwave, map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(microwave, ev);
            Assert.That(ev.Handled, Is.True, "The microwave ignored the artifact.");
        }

        await server.WaitPost(() =>
        {
            user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            microwave = entMan.SpawnAttachedTo(microwaveProto, map.GridCoords);
            artifact = entMan.SpawnAttachedTo("WGTestMicrowaveArtifact", map.GridCoords);
            artifacts.CreateNode((artifact, entMan.GetComponent<XenoArtifactComponent>(artifact)), "WGTestMicrowaveNode",
                server.ProtoMan.Index(MicrowaveTrigger));
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Use();
            Assert.That(entMan.HasComponent<XenoArtifactUnlockingComponent>(artifact), Is.False,
                "A microwave with no power microwaved it.");
            power.SetNeedsPower(microwave, false);
        });

        // It turns on at the next power update, and those come at intervals.
        await PoolManager.WaitUntil(server, () => power.IsPowered(microwave), maxTicks: 300);

        await server.WaitAssertion(() =>
        {
            Use();
            Assert.That(entMan.TryGetComponent(artifact, out XenoArtifactUnlockingComponent? unlocking), Is.True,
                "The artifact wasn't microwaved.");
            Assert.That(unlocking!.TriggeredNodeIndexes, Has.Count.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }
}
