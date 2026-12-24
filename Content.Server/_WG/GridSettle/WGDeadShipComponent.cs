namespace Content.Server._WG.GridSettle;

/// <summary>On a ship drifting far out with no working thruster, which space slows until it stops.</summary>
[RegisterComponent, Access(typeof(WGDeadShipSystem))]
public sealed partial class WGDeadShipComponent : Component;
