using System.Numerics;
using Content.Server._WG.Cleaning;
using Content.Server._WG.Wolfmed.Gore;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Content.Shared.Tag;
using Content.Shared._WG.Wolfmed.Gore;
using Content.Shared.Timing;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Fluids.EntitySystems;

public sealed partial class AbsorbentSystem
{
    [Dependency] private WGDecalCleaningSystem _decalCleaning = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private WolfmedGoreSystem _gore = default!;

    /// <summary>Entities that cover a floor without hiding it, so a click on one is meant for the floor.</summary>
    private static readonly ProtoId<TagPrototype> CatwalkTag = "Catwalk";

    /// <summary>
    /// A mop used on a wall, or on anything else fixed in place with blood over it, washes that tile. Blood on a wall is
    /// an entity nobody can click, so the click lands on the wall; a mark that can be clicked is washed the same way.
    /// Returns true if the mop did anything.
    /// </summary>
    private bool TryMopWall(EntityUid user, EntityUid used, AbsorbentComponent absorber, EntityUid target)
    {
        if (HasComp<PuddleComponent>(target) || HasComp<RefillableSolutionComponent>(target))
            return false;

        var xform = Transform(target);
        return (xform.Anchored || HasComp<WolfmedCleanableComponent>(target))
               && xform.GridUid is { } gridUid
               && TryComp(gridUid, out MapGridComponent? grid)
               && _gore.HasCleanables(gridUid, grid, _mapSystem.TileIndicesFor(gridUid, grid, xform.Coordinates))
               && TryMopFloor(user, used, absorber, xform.Coordinates);
    }

    /// <summary>
    /// A mop used on bare floor washes the cleanable decals off that tile: footprints, drag marks, blood and dirt
    /// lie where there is no puddle to mop. Blood on a wall goes the same way. Returns true if the mop did anything.
    /// </summary>
    private bool TryMopFloor(EntityUid user, EntityUid used, AbsorbentComponent absorber, EntityCoordinates location)
    {
        if (_transform.GetGrid(location) is not { } gridUid || !TryComp(gridUid, out MapGridComponent? grid))
            return false;

        var tile = _mapSystem.GetTileRef(gridUid, grid, location);
        if (!_decalCleaning.HasCleanableDecals(gridUid, grid, tile.GridIndices)
            && !_gore.HasCleanables(gridUid, grid, tile.GridIndices))
            return false;

        if (!_solutionContainerSystem.TryGetSolution(used, AbsorbentComponent.SolutionName, out var absorberSoln))
            return false;

        if (TryComp<UseDelayComponent>(used, out var useDelay) && _useDelay.IsDelayed((used, useDelay)))
            return true;

        var solution = absorberSoln.Value.Comp.Solution;
        var absorbents = _puddleSystem.GetAbsorbentReagents(solution);
        var available = solution.GetTotalPrototypeQuantity(absorbents);
        if (available == FixedPoint2.Zero)
        {
            _popups.PopupEntity(Loc.GetString("mopping-system-no-water", ("used", used)), user, user);
            return true;
        }

        // The water goes over the tile as it does when mopping a puddle, and what the floor didn't take comes back.
        var water = solution.SplitSolutionWithOnly(FixedPoint2.Min(available, absorber.PickupAmount), absorbents);
        _puddleSystem.DoTileReactions(tile, water);
        // Water only washes blood off by itself; the scrubbing takes the rest.
        var scrubbed = _decalCleaning.CleanTile(gridUid, grid, tile.GridIndices, water.Volume.Float());
        water.RemoveSolution(FixedPoint2.New(scrubbed));
        _solutionContainerSystem.AddSolution(absorberSoln.Value, water);
        _solutionContainerSystem.UpdateChemicals(absorberSoln.Value);

        _audio.PlayPvs(absorber.PickupSound, location);
        if (useDelay != null)
            _useDelay.TryResetDelay((used, useDelay));

        var userXform = Transform(user);
        var localPos = Vector2.Transform(_transform.ToMapCoordinates(location).Position, _transform.GetInvWorldMatrix(userXform));
        _melee.DoLunge(user, used, Angle.Zero, userXform.LocalRotation.RotateVec(localPos), null, false);
        return true;
    }
}
