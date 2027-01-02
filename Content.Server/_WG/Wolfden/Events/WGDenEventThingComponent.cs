using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Wolfden.Events;

/// <summary>Something that came with an event. It goes again after a while, unless somebody is near or has taken it.</summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(WGDenEventSystem))]
public sealed partial class WGDenEventThingComponent : Component
{
    /// <summary>A zone's file has what is left of it, so time on disk doesn't count.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;
}
