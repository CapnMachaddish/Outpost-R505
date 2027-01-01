namespace Content.Server._WG.InnateOrgans;

/// <summary>A body whose claws have grown long enough to work as a knife.</summary>
[RegisterComponent]
public sealed partial class WGClawBladeHostComponent : Component
{
    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The claws while they are held out; null while they are put away.</summary>
    [ViewVariables]
    public EntityUid? Blade;
}
