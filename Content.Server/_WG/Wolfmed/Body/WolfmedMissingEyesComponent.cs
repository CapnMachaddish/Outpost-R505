namespace Content.Server._WG.Wolfmed.Body;

/// <summary>A body that lost its eyes and has none in their slot: it is blind until a pair is back.</summary>
[RegisterComponent, Access(typeof(WolfmedSenseOrganSystem))]
public sealed partial class WolfmedMissingEyesComponent : Component;
