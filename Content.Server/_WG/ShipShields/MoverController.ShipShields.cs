using Content.Server._Crescent.ShipShields;
using Content.Server._WG.ShipModules;

namespace Content.Server.Physics.Controllers;

public sealed partial class MoverController
{
    [Dependency] private ShipShieldsSystem _wgShipShields = default!;
    [Dependency] private WGShipTuningSystem _wgShipTuning = default!;

    /// <summary>What a grid's raised shield field and its modules make of its linear thrust.</summary>
    private float WgShieldThrustFactor(EntityUid grid) =>
        _wgShipShields.GetWolfgateShieldThrustFactor(grid) * _wgShipTuning.Get(grid).Thrust;

    /// <summary>What a grid's raised shield field and its modules make of its turning thrust.</summary>
    private float WgShieldTurnFactor(EntityUid grid) =>
        _wgShipShields.GetWolfgateShieldTurnFactor(grid) * _wgShipTuning.Get(grid).Turn;

    /// <summary>What a grid's modules multiply the speed by past which thrust falls off.</summary>
    private float WgTopSpeedFactor(EntityUid grid) => MathF.Max(_wgShipTuning.Get(grid).TopSpeed, 0.01f);
}
