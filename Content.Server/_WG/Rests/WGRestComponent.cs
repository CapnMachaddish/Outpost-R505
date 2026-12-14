using Content.Shared._WG.Rests;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Rests;

/// <summary>A Rest: a patch of the Coda that holds still on its own, round an anchor nobody built.</summary>
[RegisterComponent]
public sealed partial class WGRestComponent : Component
{
    /// <summary>How far out its anchor keeps the Coda's hazards off, in metres; worked out when it is placed.</summary>
    [ViewVariables]
    public float Radius;

    /// <summary>The kind of pocket its rift opens on, decided when it is placed so its star shows before anyone has been.</summary>
    [ViewVariables]
    public ProtoId<WGPocketPrototype>? Kind;

    /// <summary>Kept by something that lives in it: not one of the map's own Rests, and nobody is pointed to it.</summary>
    [ViewVariables]
    public bool Kept;
}
