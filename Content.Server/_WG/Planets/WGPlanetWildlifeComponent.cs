using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Planets;

/// <summary>Ambient animals that may retire only while wild, untouched and far from every observer.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGPlanetWildlifeComponent : Component
{
    [DataField] public EntityUid Ground;
    [DataField] public bool Protected;

    /// <summary>Whether someone dragged it or it left the ground it was born on; its corpse is then somebody's.</summary>
    [DataField] public bool Taken;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan LastNearby;
}
