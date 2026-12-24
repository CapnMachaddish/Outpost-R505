using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceTajaran;

/// <summary>Natural ground an animal can bathe in, by the floor tiles it is made of.</summary>
[Prototype("wgDustGround")]
public sealed partial class WGDustGroundPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What it is called in "rolls in the ...".</summary>
    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public HashSet<ProtoId<ContentTileDefinition>> Tiles = new();

    /// <summary>The color of the mark a bath leaves on it.</summary>
    [DataField(required: true)]
    public Color Mark;

    /// <summary>Whether it takes heat out of a body that is running hot.</summary>
    [DataField]
    public bool Cools;
}

/// <summary>Drops the body on natural ground to roll in it.</summary>
public sealed partial class WGDustBathActionEvent : InstantActionEvent;

/// <summary>Raised on a body that has rolled for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGDustBathDoAfterEvent : SimpleDoAfterEvent;