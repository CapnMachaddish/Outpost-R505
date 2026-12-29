using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Sinks;

/// <summary>A sink with a tap, to wash hands under and to wet rags, towels and mops.</summary>
[RegisterComponent]
public sealed partial class WGSinkComponent : Component
{
    /// <summary>Whether it has a tap. Off for things built from a sink that hold something else, such as an ice box.</summary>
    [DataField]
    public bool Tap = true;

    /// <summary>Clean water spent on washing hands.</summary>
    [DataField]
    public FixedPoint2 WashCost = 5;

    [DataField]
    public TimeSpan WashTime = TimeSpan.FromSeconds(2);

    [DataField]
    public SoundSpecifier WashSound = new SoundCollectionSpecifier("FootstepWater");
}

[Serializable, NetSerializable]
public sealed partial class WGSinkWashDoAfterEvent : SimpleDoAfterEvent;
