namespace Content.Server._WG.InnateOrgans;

/// <summary>A body with glands that strike.</summary>
[RegisterComponent]
public sealed partial class WGStrikerComponent : Component
{
    [ViewVariables]
    public HashSet<EntityUid> Glands = new();
}
