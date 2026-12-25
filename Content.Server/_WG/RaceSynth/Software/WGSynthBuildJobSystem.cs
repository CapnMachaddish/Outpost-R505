using System.Linq;
using Content.Server.Construction;
using Content.Server.Construction.Components;
using Content.Shared._WG.RaceSynth.Software;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Construction.Steps;
using Content.Shared.Tools.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSynth.Software;

/// <summary>Keeps a Synth's programs off construction steps that take a thing apart: a wall coming down is breaking in.</summary>
public sealed partial class WGSynthBuildJobSystem : EntitySystem
{
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedToolSystem _tools = default!;

    private const string BuildEvent = nameof(ConstructionInteractDoAfterEvent);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ConstructionComponent, WGSynthJobCheckEvent>(OnCheck);
    }

    private void OnCheck(Entity<ConstructionComponent> ent, ref WGSynthJobCheckEvent args)
    {
        if (args.Job.Used is { } used && WGSynthJobSystem.NameOf(args.Job) == BuildEvent)
            args.Refused |= TakesApart(ent, used);
    }

    /// <summary>Whether using the tool leads to a node that is closer to the thing being gone than the one it is at.</summary>
    public bool TakesApart(Entity<ConstructionComponent> ent, EntityUid used)
    {
        var comp = ent.Comp;
        if (_construction.GetCurrentNode(ent, comp) is not { } node || comp.DeconstructionNode is not { } gone
            || !_prototypes.TryIndex<ConstructionGraphPrototype>(comp.Graph, out var graph) || !graph.Nodes.ContainsKey(gone))
            return true;

        // Between two steps the edge is known. At a node the tool picks it.
        var edges = comp.EdgeIndex is { } index && index < node.Edges.Count
            ? new[] { node.Edges[index] }
            : node.Edges.Where(edge => edge.Steps.Count > 0 && edge.Steps[0] is ToolConstructionGraphStep step && _tools.HasQuality(used, step.Tool));

        var left = Distance(graph, node.Name, gone);
        return edges.Any(edge => Distance(graph, edge.Target, gone) < left);
    }

    /// <summary>Steps from one node to another, or a great many if there is no way.</summary>
    private static int Distance(ConstructionGraphPrototype graph, string from, string to)
    {
        return graph.Path(from, to)?.Length ?? int.MaxValue;
    }
}
