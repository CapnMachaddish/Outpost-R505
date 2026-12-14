using Robust.Shared.Audio;

namespace Content.Server._WG.Lattice;

/// <summary>A machine that, powered and anchored, keeps the Coda from tripping or fluttering its ship's power.</summary>
[RegisterComponent]
public sealed partial class WGCodaSurgeBusComponent : Component;

/// <summary>A lamp that, powered and anchored, lets nothing come aboard near it and sounds when something boards elsewhere.</summary>
[RegisterComponent]
public sealed partial class WGCodaWatchLampComponent : Component
{
    /// <summary>How far its light keeps a boarding off, in metres.</summary>
    [DataField]
    public float Range = 5f;

    [DataField]
    public SoundSpecifier Alarm = new SoundPathSpecifier("/Audio/Effects/alert.ogg");
}

/// <summary>A machine that, powered and anchored, bleeds soaked-in Drift off its ship's hull once it is out of the Coda.</summary>
[RegisterComponent]
public sealed partial class WGHullScrubberComponent : Component
{
    /// <summary>Points of soaked-in Drift it clears a minute.</summary>
    [DataField]
    public float Rate = 1f;
}

/// <summary>A machine that, powered and anchored, lets its ship's scopes read through the Coda's static near the ship.</summary>
[RegisterComponent]
public sealed partial class WGSurveyArrayComponent : Component
{
    /// <summary>How far from the ship its scopes read clear, in metres.</summary>
    [DataField]
    public float Range = 1500f;
}
