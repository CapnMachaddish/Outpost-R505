using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;

namespace Content.Server._WG.CharacterSize;

/// <summary>Remember the individual organ's unscaled volume across profile changes and transplants.</summary>
[RegisterComponent]
public sealed partial class WGStomachCapacityComponent : Component
{
    /// <summary>Volume before size modifiers.</summary>
    [DataField]
    public FixedPoint2 Original;

    /// <summary>Limit to reach as any excess contents digest.</summary>
    [DataField]
    public FixedPoint2 Target;
}

public sealed partial class CharacterSizeSystem
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    private void InitializeDigestion()
    {
        SubscribeLocalEvent<StomachComponent, OrganAddedToBodyEvent>(OnStomachAdded);
        SubscribeLocalEvent<StomachComponent, OrganRemovedFromBodyEvent>(OnStomachRemoved);
        SubscribeLocalEvent<WGStomachCapacityComponent, SolutionContainerChangedEvent>(OnContentsChanged);
    }

    private void OnStomachAdded(Entity<StomachComponent> ent, ref OrganAddedToBodyEvent args)
    {
        FitStomach(ent, _shape.Metrics(args.Body).Stomach);
    }

    private void OnStomachRemoved(Entity<StomachComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        if (!TerminatingOrDeleted(ent))
            FitStomach(ent, 1f);
    }

    private void FitStomachs(EntityUid uid, float factor)
    {
        if (!TryComp<BodyComponent>(uid, out var body)
            || !_body.TryGetBodyOrganEntityComps<StomachComponent>((uid, body), out var stomachs))
            return;

        foreach (var stomach in stomachs)
            FitStomach(stomach.Owner, factor);
    }

    /// <summary>Change only the container limit. A full stomach keeps everything already swallowed.</summary>
    private void FitStomach(EntityUid uid, float factor)
    {
        factor *= CompOrNull<WGStomachShareComponent>(uid)?.Share ?? 1f;
        if (factor == 1f && !HasComp<WGStomachCapacityComponent>(uid))
            return;

        if (!_solutions.TryGetSolution(uid, StomachSystem.DefaultSolutionName, out var solution, out var contents))
            return;

        var capacity = EnsureComp<WGStomachCapacityComponent>(uid);
        if (capacity.Original == 0)
            capacity.Original = contents.MaxVolume;

        capacity.Target = capacity.Original * factor;
        _solutions.SetCapacity(solution.Value, FixedPoint2.Max(capacity.Target, contents.Volume));
        if (factor == 1f && contents.Volume <= capacity.Target)
            RemComp<WGStomachCapacityComponent>(uid);
    }

    private void OnContentsChanged(Entity<WGStomachCapacityComponent> ent, ref SolutionContainerChangedEvent args)
    {
        if (args.SolutionId != StomachSystem.DefaultSolutionName || args.Solution.MaxVolume <= ent.Comp.Target
            || args.Solution.Volume >= args.Solution.MaxVolume)
            return;

        if (_solutions.TryGetSolution(ent.Owner, args.SolutionId, out var solution))
            _solutions.SetCapacity(solution.Value, FixedPoint2.Max(ent.Comp.Target, args.Solution.Volume));
    }
}
