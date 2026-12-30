namespace Content.Server._WG.Intimacy;

/// <summary>The organs for private interactions that work in a body. Never sent to clients.</summary>
[RegisterComponent]
public sealed partial class WGIntimateOrgansComponent : Component
{
    [ViewVariables]
    public readonly HashSet<EntityUid> Organs = new();
}
