using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceRodentia.Cheeks;

/// <summary>Cheeks to stuff small things in. The client only needs to know that they are there, for the strip window.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGCheeksComponent : Component
{
    public const string ContainerId = "wg_rodentia_cheeks";

    /// <summary>The storage that stands for the cheeks.</summary>
    [DataField]
    public EntProtoId PouchPrototype = "WGRodentiaCheekPouch";

    [DataField]
    public EntProtoId Action = "WGActionCheekPouches";

    /// <summary>The least damage of one hit that makes everything come out.</summary>
    [DataField]
    public FixedPoint2 HardBlow = 10;

    /// <summary>How long someone else takes to go through these cheeks.</summary>
    [DataField]
    public TimeSpan SearchDelay = TimeSpan.FromSeconds(3);

    [DataField]
    public SoundSpecifier SpitSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");

    [ViewVariables]
    public EntityUid? Pouch;

    [ViewVariables]
    public EntityUid? ActionEntity;

    [ViewVariables]
    public bool Full;

    /// <summary>Whether the mumble came with the full cheeks, and so goes with them.</summary>
    [ViewVariables]
    public bool Mumbles;
}
