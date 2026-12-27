using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Mobs.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.BloodTrail;

/// <summary>
/// Stains a mob that touches a puddle, so <see cref="FootPrintsSystem"/> tracks it across the floor. Works on
/// floor contact alone. Small puddles leave a fainter stain, even below the slip threshold.
/// </summary>
public sealed partial class PuddleFootPrintsSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private Content.Server._WG.Liquids.WGCoatingSystem _coats = default!;
    [Dependency] private FootPrintsSystem _footPrints = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

    /// <summary>A puddle with more water in it than this share leaves no stain.</summary>
    public const float WaterShare = 0.8f;

    /// <summary>A full set of wet footprints or one full body smear.</summary>
    public static readonly FixedPoint2 StainDrain = FixedPoint2.New(5);

    private static readonly ProtoId<ReagentPrototype> Water = "Water";

    private EntityQuery<MobStateComponent> _mobQuery;

    public override void Initialize()
    {
        base.Initialize();

        _mobQuery = GetEntityQuery<MobStateComponent>();

        SubscribeLocalEvent<PuddleComponent, StartCollideEvent>(OnStartCollide);
    }

    private void OnStartCollide(Entity<PuddleComponent> ent, ref StartCollideEvent args)
    {
        var other = args.OtherEntity;
        if (!args.OtherFixture.Hard || !_mobQuery.HasComp(other) || !_footPrints.IsGrounded(other))
            return;

        if (!_solutions.TryGetSolution(ent.Owner, ent.Comp.SolutionName, out var soln, out var solution)
            || solution.Volume <= FixedPoint2.Zero)
            return;

        var water = solution.GetTotalPrototypeQuantity(Water);
        if (water > solution.Volume * WaterShare)
        {
            if (water == solution.Volume)
                _coats.WashSoles(other, Math.Min(1f, (water / StainDrain).Float()));
            return;
        }

        if (!_appearance.TryGetData<Color>(ent, PuddleVisuals.SolutionColor, out var color))
            return;

        // Surface contact refreshes tracks even when the boots cannot absorb any more liquid.
        var contact = FixedPoint2.Min(solution.Volume, StainDrain);
        _footPrints.Stain(other, color.WithAlpha(color.A * (contact / StainDrain).Float()), _coats.IsBlood(solution));
        var taken = _footPrints.IsDragging(other) ? contact : _coats.WetSoles(other, solution, contact);
        if (taken > 0)
            _solutions.SplitSolution(soln.Value, taken);
    }
}
