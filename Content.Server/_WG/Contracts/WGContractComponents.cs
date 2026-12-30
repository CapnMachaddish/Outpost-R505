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

/// <summary>A derelict loaded for a contract. Wild drones leave it alone until someone is aboard.</summary>
[RegisterComponent]
public sealed partial class WGContractWreckComponent : Component;

/// <summary>A package, crate or recovered item that belongs to a live contract.</summary>
[RegisterComponent]
public sealed partial class WGContractItemComponent : Component
{
    [ViewVariables]
    public int Contract;

    /// <summary>Set once it has counted towards its contract, so its removal does not fail it.</summary>
    [ViewVariables]
    public bool Delivered;

    /// <summary>Set once its carrier was told to set it down on its errand's pad.</summary>
    [ViewVariables]
    public bool PadHinted;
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

/// <summary>A shop chit: a one-off discount at its contractor's station, or a note or card per <see cref="Kinds"/>, <see cref="Anywhere"/> and <see cref="Reusable"/>.</summary>
[RegisterComponent]
public sealed partial class WGContractChitComponent : Component
{
    [DataField(required: true)]
    public Robust.Shared.Prototypes.ProtoId<Shared._WG.Contracts.WGContractorPrototype> Contractor;

    [DataField]
    public float Discount = 0.2f;

    /// <summary>The most it takes off, in thalers.</summary>
    [DataField]
    public int MaxOff = 5000;

    /// <summary>The services it covers; empty for those its contractor runs at its station.</summary>
    [DataField]
    public List<Shared._WG.ShipCommand.WGShipServiceKind> Kinds = new();

    /// <summary>Whether it works at any station, not only its contractor's.</summary>
    [DataField]
    public bool Anywhere;

    /// <summary>Whether it is kept after use, like a loyalty card.</summary>
    [DataField]
    public bool Reusable;

    /// <summary>The character it is bound to, who alone may use it; null for anyone.</summary>
    [ViewVariables]
    public WGContractHolder? Holder;
}

/// <summary>A recall beacon: after a countdown in hand, brings its holder to the contractor's station and is spent.</summary>
[RegisterComponent]
public sealed partial class WGContractRecallBeaconComponent : Component
{
    /// <summary>The contractor whose station it brings its holder to; set when it is given.</summary>
    [DataField]
    public string Contractor = "WGContractorCaelPort";

    /// <summary>Seconds from setting it off to the recall.</summary>
    [DataField]
    public float Delay = 15f;

    [ViewVariables]
    public EntityUid? ArmedBy;

    [ViewVariables]
    public TimeSpan ArmedUntil;
}

/// <summary>A shuttle a contractor lent through a favour: it goes back once its time is up and nobody is aboard.</summary>
[RegisterComponent]
public sealed partial class WGContractLoanerComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;

    /// <summary>Who borrowed it, told when it is due and when it goes.</summary>
    [ViewVariables]
    public WGContractHolder Holder;

    /// <summary>Whether its borrower has been told it is overdue.</summary>
    [ViewVariables]
    public bool Warned;

    /// <summary>The station it was lent at, where anyone still aboard at the hard deadline is set down.</summary>
    [ViewVariables]
    public EntityUid? Station;

    /// <summary>Everything aboard when it was lent, which goes back with it wherever it was carried off to.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Fittings = new();
}

/// <summary>Something a contractor lent through a favour, gone back when the loan runs out.</summary>
[RegisterComponent]
public sealed partial class WGContractLoanComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;

    /// <summary>
    /// What it held when lent, which goes back with it, taken out since or not; anything put in it since is left behind.
    /// </summary>
    [ViewVariables]
    public HashSet<EntityUid> Parts = new();
}
