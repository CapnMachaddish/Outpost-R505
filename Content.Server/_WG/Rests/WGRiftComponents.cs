using System.Numerics;
using Content.Shared._WG.Rests;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Rests;

/// <summary>A rift: a ship that holds inside it for a few seconds is carried to where it leads.</summary>
[RegisterComponent]
public sealed partial class WGRiftComponent : Component
{
    /// <summary>The Rest it belongs to: the one it stands in, or for a rift in a pocket, the one it leads back to.</summary>
    [ViewVariables]
    public EntityUid Rest;

    /// <summary>Whether it stands in a pocket and leads back; otherwise it stands in its Rest and leads to the pocket.</summary>
    [ViewVariables]
    public bool Back;

    [DataField]
    public float Radius = 40f;

    /// <summary>How long a ship must hold inside before it is taken.</summary>
    [DataField]
    public float Dwell = 3f;

    /// <summary>The stack type the rift takes one of from a ship before it carries her; null for a rift that asks nothing.</summary>
    [DataField]
    public string? Toll = "WGExoticMatter";

    /// <summary>What a crew hears as the rift carries them: the chord it was holding, resolved.</summary>
    [DataField]
    public SoundSpecifier? Carried = new SoundPathSpecifier("/Audio/_WG/Rests/rift_resolve.ogg");

    /// <summary>Where it was opened; a rift never moves, so anything that carries it off is undone.</summary>
    [ViewVariables]
    public Vector2 Home;

    [ViewVariables]
    public Dictionary<EntityUid, float> Holding = new();

    /// <summary>Ships turned away for want of the toll, and when their crews may be told again.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, TimeSpan> Refused = new();
}

/// <summary>A ship just through a rift; no rift takes it again until this runs out.</summary>
[RegisterComponent]
public sealed partial class WGRiftGraceComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>On a map: a pocket, the small place behind one Rest's rift.</summary>
[RegisterComponent]
public sealed partial class WGPocketComponent : Component
{
    [ViewVariables]
    public EntityUid Rest;

    /// <summary>What kind of pocket it is; null for a bare one with no star.</summary>
    [ViewVariables]
    public ProtoId<WGPocketPrototype>? Kind;

    /// <summary>Where its way back stands, and so where ships come out.</summary>
    [ViewVariables]
    public Vector2 Entry;
}

/// <summary>On a hull found adrift in a pocket: nobody's, until a crew brings it home through the rift.</summary>
[RegisterComponent]
public sealed partial class WGDerelictComponent : Component
{
}
