namespace Content.Server._WG.Tugs;

/// <summary>A crate strapped to a trolley's bed; alt-clicking it takes it off.</summary>
[RegisterComponent, Access(typeof(WGTugSystem))]
public sealed partial class WGTrolleyCargoComponent : Component
{
    /// <summary>The trolley the crate is strapped to.</summary>
    [DataField]
    public EntityUid Trolley;
}
