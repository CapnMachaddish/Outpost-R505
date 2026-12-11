namespace Content.Server._WG.Contracts;

/// <summary>A contract board; cargo for its contracts is left beside it.</summary>
[RegisterComponent]
public sealed partial class WGContractBoardComponent : Component
{
    /// <summary>Which contractors post here, by their <see cref="Shared._WG.Contracts.WGContractorPrototype.Board"/>.</summary>
    [DataField]
    public string Board = Shared._WG.Contracts.WGContractBoards.Central;
}

/// <summary>Where a station hands out contract cargo; else its warp point, else its centre.</summary>
[RegisterComponent]
public sealed partial class WGContractDropComponent : Component;

/// <summary>A package, crate or recovered item that belongs to a live contract.</summary>
[RegisterComponent]
public sealed partial class WGContractItemComponent : Component
{
    [ViewVariables]
    public int Contract;

    /// <summary>Set once it has counted towards its contract, so its removal does not fail it.</summary>
    [ViewVariables]
    public bool Delivered;
}

/// <summary>An extraction beacon handed out with a planetside recovery: lifts its finds off their world for less pay.</summary>
[RegisterComponent]
public sealed partial class WGContractBeaconComponent : Component
{
    [ViewVariables]
    public int Contract;
}

/// <summary>Cargo an inspection contract asks to be searched; its holder's crew get a verb to do it.</summary>
[RegisterComponent]
public sealed partial class WGContractInspectableComponent : Component
{
    [ViewVariables]
    public int Contract;
}

/// <summary>Marks the Contracts PDA app.</summary>
[RegisterComponent]
public sealed partial class WGContractCartridgeComponent : Component;

/// <summary>A construction kit; set down on its contract's site, it unfolds into <see cref="Unfold"/>.</summary>
[RegisterComponent]
public sealed partial class WGContractKitComponent : Component
{
    [DataField(required: true)]
    public Robust.Shared.Prototypes.EntProtoId Unfold;

    /// <summary>The blocked tile its holder was last told about, so the warning isn't repeated every check.</summary>
    [ViewVariables]
    public Robust.Shared.Maths.Vector2i? BlockedAt;
}

/// <summary>A built outpost's pad: a planetside delivery set down beside it on its world counts as handed in.</summary>
[RegisterComponent]
public sealed partial class WGContractTurnInPadComponent : Component
{
    /// <summary>How close, in metres, a delivery must be set down.</summary>
    [DataField]
    public float Range = 3f;
}

/// <summary>A planetside den: while a player is near, it breeds its contract world's common wildlife, a few at a time.</summary>
[RegisterComponent]
public sealed partial class WGContractDenComponent : Component
{
    /// <summary>Seconds between births, rolled between X and Y.</summary>
    [DataField]
    public System.Numerics.Vector2 Interval = new(60f, 90f);

    /// <summary>Most of its own alive at once.</summary>
    [DataField]
    public int Cap = 2;

    /// <summary>How close, in metres, a player must be for it to breed.</summary>
    [DataField]
    public float Range = 16f;

    [ViewVariables]
    public TimeSpan? NextBirth;

    /// <summary>What it bred that still lives.</summary>
    [ViewVariables]
    public List<EntityUid> Brood = new();
}

/// <summary>A supply or mining parcel: goods used on it, or it on goods, are taken as far as the manifest still needs.</summary>
[RegisterComponent]
public sealed partial class WGContractParcelComponent : Component;
