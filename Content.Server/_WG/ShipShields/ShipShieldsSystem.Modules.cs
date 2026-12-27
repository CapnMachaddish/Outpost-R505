using Content.Server._WG.ShipModules;
using Content.Server._WG.ShipShields;
using Content.Shared._Crescent.ShipShields;

namespace Content.Server._Crescent.ShipShields;

// What ship modules do to a ship's heat: how much it holds, how it cools, and what happens when it is full.
public sealed partial class ShipShieldsSystem
{
    [Dependency] private WGShipTuningSystem _wgTuning = default!;

    /// <summary>Share of capacity a full ship is left at when its modules keep the field from overloading.</summary>
    private const float NoOverloadHeat = 0.98f;

    /// <summary>Applies a change of a ship's modules: resizes what it holds and drops a field they don't allow.</summary>
    public void RefreshWolfgateShipTuning(EntityUid grid)
    {
        if (TerminatingOrDeleted(grid))
            return;
        if (TryComp<WGShipHeatComponent>(grid, out var hull))
        {
            SizeWolfgateHull(grid, hull);
            SyncWolfgateShipHeat(grid);
        }
        if (_wgTuning.Get(grid).ShieldsDown)
            LowerWolfgateShield(grid, "ship module");
    }

    /// <summary>Whether a ship's field is hardened by a fortress shield.</summary>
    public bool IsWolfgateShieldHardened(EntityUid grid)
    {
        return HasComp<Content.Shared._WG.ShipShields.WGShipShieldHardenedComponent>(grid);
    }

    /// <summary>Takes soft heat off a ship and returns how much went. Hard heat stays.</summary>
    public float ShedWolfgateSoftHeat(EntityUid grid, float amount)
    {
        SyncWolfgateShipHeat(grid);
        if (!TryComp<WGShipHeatComponent>(grid, out var hull) || !float.IsFinite(amount))
            return 0f;
        var shed = Math.Clamp(amount, 0f, MathF.Max(0f, hull.Heat - hull.Hard));
        hull.Heat -= shed;
        SyncWolfgateShipHeat(grid);
        return shed;
    }

    /// <summary>Turns hard heat soft and returns how much; the ship holds as much heat as before.</summary>
    public float SoftenWolfgateHardHeat(EntityUid grid, float amount)
    {
        SyncWolfgateShipHeat(grid);
        if (!TryComp<WGShipHeatComponent>(grid, out var hull) || !float.IsFinite(amount))
            return 0f;
        var softened = Math.Clamp(amount, 0f, MathF.Max(0f, hull.Hard));
        hull.Hard -= softened;
        return softened;
    }

    /// <summary>Clears all of a ship's heat at once.</summary>
    public void ClearWolfgateShipHeat(EntityUid grid)
    {
        SyncWolfgateShipHeat(grid);
        if (!TryComp<WGShipHeatComponent>(grid, out var hull))
            return;
        hull.Heat = 0f;
        hull.Hard = 0f;
        SyncWolfgateShipHeat(grid);
    }

    /// <summary>Sends one round of heat plumes off a hull's edge, as a vent does; <paramref name="first"/> finds where they can leave.</summary>
    public void EmitWolfgatePlumes(EntityUid grid, bool first)
    {
        if (TerminatingOrDeleted(grid))
            return;
        var hull = EnsureComp<WGShipHeatComponent>(grid);
        if (first)
            FindWolfgatePlumes(grid, hull);
        SpawnWolfgatePlumes(grid, hull);
    }

    /// <summary>Tells effects that a ship is as hot as it gets. Handlers must not touch its heat.</summary>
    private void RaiseWolfgateHeatFull(EntityUid grid, float excess)
    {
        var ev = new WGShipHeatFullEvent(grid, excess);
        RaiseLocalEvent(ref ev);
    }
}
