using Content.Shared._WG.Encounters;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Contracts;

/// <summary>A Favours-tab call-in, paid in favours, standing or both, limited per shift.</summary>
[Prototype("wgContractCallIn")]
public sealed partial class WGContractCallInPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<WGContractorPrototype> Contractor;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>Favours it costs.</summary>
    [DataField]
    public int Favours;

    /// <summary>Standing it costs, never taken below neutral.</summary>
    [DataField]
    public int Standing;

    /// <summary>Thalers it costs from the caller's account, less their rank's discount with the contractor: the counter's stock.</summary>
    [DataField]
    public int Thalers;

    /// <summary>The standing needed to ask for it.</summary>
    [DataField]
    public int From;

    /// <summary>How many times a character may ask for it each shift.</summary>
    [DataField]
    public int PerShift = 1;

    /// <summary>Order on the contractor's card.</summary>
    [DataField]
    public int Order;

    /// <summary>A story the character must have finished before they may ask; the story's reward opens it.</summary>
    [DataField]
    public ProtoId<WGContractStoryPrototype>? Story;

    [DataField(required: true)]
    public WGContractCallInEffect Effect = default!;
}

/// <summary>What a call-in does; the server carries each kind out.</summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class WGContractCallInEffect;

/// <summary>Hands the caller things to keep, or lends them for a while, after which they go back.</summary>
public sealed partial class WGContractCallInGive : WGContractCallInEffect
{
    [DataField(required: true)]
    public List<WGContractCallInItem> Items = new();
}

/// <summary>One thing handed over, and how many: a stack's count for something stacked.</summary>
[DataDefinition]
public sealed partial class WGContractCallInItem
{
    [DataField(required: true)]
    public EntProtoId Id;

    [DataField]
    public int Amount = 1;

    /// <summary>Minutes it is lent for; 0 gives it to keep.</summary>
    [DataField]
    public float LoanMinutes;

    /// <summary>A name and description for it, each taking $contractor; null keeps its own.</summary>
    [DataField]
    public LocId? Name;

    [DataField]
    public LocId? Description;

    /// <summary>Binds a shop chit or card to the caller and to the contractor that gave it, so it is theirs alone.</summary>
    [DataField]
    public bool Bind;
}

/// <summary>Pays thalers into the caller's account.</summary>
public sealed partial class WGContractCallInPay : WGContractCallInEffect
{
    [DataField(required: true)]
    public int Amount;
}

/// <summary>Drops a supply pod beside the caller, on a world's ground only.</summary>
public sealed partial class WGContractCallInDropPod : WGContractCallInEffect
{
    [DataField(required: true)]
    public List<WGContractCallInItem> Items = new();
}

/// <summary>Has the contractor post new work at once, held for the caller alone for a while.</summary>
public sealed partial class WGContractCallInPost : WGContractCallInEffect
{
    [DataField]
    public float HoldMinutes = 10f;
}

/// <summary>Raises the pay of the caller's live contract for the contractor, once per contract.</summary>
public sealed partial class WGContractCallInRaise : WGContractCallInEffect
{
    [DataField]
    public float Share = 0.2f;
}

/// <summary>Has the contractor commend the caller by name on the cargo channel.</summary>
public sealed partial class WGContractCallInCommend : WGContractCallInEffect;

/// <summary>Changes faction scrip the caller holds in hand into another: so many of any listed stack for so many of the new one.</summary>
public sealed partial class WGContractCallInExchange : WGContractCallInEffect
{
    /// <summary>The stacks it takes.</summary>
    [DataField(required: true)]
    public List<ProtoId<StackPrototype>> From = new();

    [DataField]
    public int Take = 5;

    /// <summary>A single of the scrip it gives.</summary>
    [DataField(required: true)]
    public EntProtoId To;

    [DataField]
    public int Give = 3;
}

/// <summary>Sends a friendly wing to escort the caller's ship for a while; in open space aboard a ship only.</summary>
public sealed partial class WGContractCallInEscort : WGContractCallInEffect
{
    [DataField(required: true)]
    public ProtoId<WGEncounterPrototype> Encounter;

    /// <summary>Metres from the caller's ship the wing arrives at.</summary>
    [DataField]
    public float Distance = 800f;
}

/// <summary>Tells the caller where the best sales in the sector are right now.</summary>
public sealed partial class WGContractCallInMarketTip : WGContractCallInEffect
{
    [DataField]
    public int Count = 3;
}

/// <summary>Lets the caller take more crates of the capped goods (luxuries) from each station's vendors for a while.</summary>
public sealed partial class WGContractCallInImportLicence : WGContractCallInEffect
{
    [DataField]
    public int Extra = 3;

    /// <summary>Minutes it lasts; 0 for the rest of the shift.</summary>
    [DataField]
    public float Minutes;
}

/// <summary>Lends a shuttle docked at the caller's station; it goes back once its time is up and it is empty.</summary>
public sealed partial class WGContractCallInLoaner : WGContractCallInEffect
{
    /// <summary>The vessel lent, by its shipyard id.</summary>
    [DataField(required: true)]
    public string Vessel = string.Empty;

    [DataField]
    public float Minutes = 45f;
}

/// <summary>Marks every open warrant on the world the caller stands on, on its radars, and tells them where each is.</summary>
public sealed partial class WGContractCallInWarrants : WGContractCallInEffect;

/// <summary>Shows the caller the hidden markets in their Market app, for a while or for the rest of the shift.</summary>
public sealed partial class WGContractCallInHiddenMarket : WGContractCallInEffect
{
    /// <summary>Minutes the look lasts; 0 for the rest of the shift.</summary>
    [DataField]
    public float Minutes;
}
