namespace Content.Shared._WG.ShipModules;

/// <summary>Burn drive: for the module's duration the ship is driven hard along its nose, wherever that points.</summary>
public sealed partial class WGBurnDriveEffect : WGShipModuleEffect
{
    /// <summary>Speed a whole burn adds to a hull of <see cref="ReferenceMass"/> or less, in metres per second.</summary>
    [DataField]
    public float DeltaV = 60f;

    /// <summary>Speed along the nose at which the drive stops pushing.</summary>
    [DataField]
    public float MaxSpeed = 55f;

    /// <summary>Hull mass up to which the drive gives its full push; a heavier hull gets less.</summary>
    [DataField]
    public float ReferenceMass = 150f;

    /// <summary>Smallest share of <see cref="DeltaV"/> a heavy hull still gets.</summary>
    [DataField]
    public float MinScale = 0.4f;
}
