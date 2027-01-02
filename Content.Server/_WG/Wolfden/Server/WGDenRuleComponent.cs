namespace Content.Server._WG.Wolfden.Server;

/// <summary>Runs a round of Wolfden: whoever joins wakes up in the hub.</summary>
[RegisterComponent, Access(typeof(WGDenRuleSystem))]
public sealed partial class WGDenRuleComponent : Component;
