using Robust.Shared.Map.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Leaves out of a saved ship what an AI looked at and moved. Its eye isn't saved with it, and each such reference to
/// nothing logs an error when the ship is loaded.
/// </summary>
public sealed partial class WGAiSaveSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AfterSerializationEvent>(OnSaved);
    }

    private void OnSaved(AfterSerializationEvent args)
    {
        if (!args.Node.TryGet<SequenceDataNode>("entities", out var kinds))
            return;

        foreach (var node in kinds)
        {
            // Only what can look through an eye: a few of a ship's hundreds of kinds.
            if (node is not MappingDataNode kind
                || !kind.TryGet<ValueDataNode>("proto", out var id)
                || !_proto.TryIndex<EntityPrototype>(id.Value, out var proto)
                || !proto.HasComp<EyeComponent>(_factory)
                || !kind.TryGet<SequenceDataNode>("entities", out var entities))
                continue;

            foreach (var entity in entities)
            {
                if (entity is MappingDataNode saved && saved.TryGet<SequenceDataNode>("components", out var components))
                    Clean(components);
            }
        }
    }

    private static void Clean(SequenceDataNode components)
    {
        for (var i = components.Count - 1; i >= 0; i--)
        {
            if (components[i] is not MappingDataNode comp || !comp.TryGet<ValueDataNode>("type", out var type))
                continue;

            switch (type.Value)
            {
                case "Eye" when PointsNowhere(comp, "target"):
                    comp.Remove("target");
                    break;
                case "RelayInputMover" when PointsNowhere(comp, "relayEntity"):
                case "PausedPilotingRelay" when PointsNowhere(comp, "relayTarget"):
                    components.RemoveAt(i);
                    break;
            }
        }
    }

    private static bool PointsNowhere(MappingDataNode comp, string field)
    {
        return comp.TryGet<ValueDataNode>(field, out var value) && value.Value == "invalid";
    }
}
