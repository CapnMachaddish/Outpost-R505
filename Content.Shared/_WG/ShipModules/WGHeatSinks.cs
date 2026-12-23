namespace Content.Shared._WG.ShipModules;

/// <summary>Emergency flush: dumps the ship's soft heat over <see cref="FlushTime"/> with the field still up.</summary>
public sealed partial class WGEmergencyFlushEffect : WGShipModuleEffect
{
    /// <summary>Seconds the flush takes to shed all the soft heat the ship held when it was fired.</summary>
    [DataField]
    public float FlushTime = 2f;

    /// <summary>Least share of the ship's capacity in soft heat worth a flush; less is refused.</summary>
    [DataField]
    public float MinHeat = 0.02f;
}

/// <summary>
/// Heat exchanger: while fitted, turns the ship's hard heat into soft, even under fire. The ship holds as much heat as
/// before. Idle while the field is hardened.
/// </summary>
public sealed partial class WGHeatExchangerEffect : WGShipModuleEffect
{
    /// <summary>Share of the ship's capacity turned from hard to soft each second.</summary>
    [DataField]
    public float Rate = 0.006f;
}
