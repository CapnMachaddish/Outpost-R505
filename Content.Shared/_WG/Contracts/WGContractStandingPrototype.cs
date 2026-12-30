using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Contracts;

/// <summary>How standing is counted: ranks, gains, losses and drift. The sector's is <c>WGContractStanding</c>.</summary>
[Prototype("wgContractStanding")]
public sealed partial class WGContractStandingPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The ranks from the worst up, each holding from its points. The first holds below all the others.</summary>
    [DataField(required: true)]
    public List<WGContractRank> Ranks = new();

    /// <summary>Standing a finished job earns, by its tier from 1.</summary>
    [DataField(required: true)]
    public List<int> Gain = new();

    /// <summary>Share of that gain added for each bonus objective met.</summary>
    [DataField]
    public float BonusGain = 0.1f;

    /// <summary>Work this many tiers below the rank's top earns only <see cref="BeneathShare"/> of its gain.</summary>
    [DataField]
    public int BeneathTiers = 2;

    [DataField]
    public float BeneathShare = 0.25f;

    /// <summary>Standing lost for a contract failed or abandoned.</summary>
    [DataField]
    public int Loss = 100;

    /// <summary>Standing never goes past these.</summary>
    [DataField]
    public int Min = -2000;

    [DataField]
    public int Max = 10000;

    /// <summary>Seconds a newly posted offer is shown only to those whose rank with its contractor gives a first look.</summary>
    [DataField]
    public float FirstLookSeconds = 120f;

    /// <summary>Recent changes kept on each contractor's card.</summary>
    [DataField]
    public int Ledger = 5;

    /// <summary>Standing added for each job in a row before this one for the same contractor this shift.</summary>
    [DataField]
    public float StreakStep = 0.1f;

    /// <summary>The most steps of <see cref="StreakStep"/> a streak adds.</summary>
    [DataField]
    public int StreakSteps = 3;

    /// <summary>Jobs in a row after which the contractor pays its regular's rate.</summary>
    [DataField]
    public int RegularAt = 3;

    /// <summary>Share added to pay at the regular's rate.</summary>
    [DataField]
    public float RegularPay = 0.05f;

    /// <summary>Every this many jobs in a row earns a favour; 0 for none.</summary>
    [DataField]
    public int StreakFavourEvery = 5;

    /// <summary>The most favours a character may hold with one contractor.</summary>
    [DataField]
    public int MaxFavours = 3;

    /// <summary>Favours are lost when standing falls below this.</summary>
    [DataField]
    public int FavoursFrom;

    /// <summary>Minutes a favour holds an offer for its caller alone.</summary>
    [DataField]
    public float HoldMinutes = 10f;

    /// <summary>Minutes a favour adds to a live contract, once per contract.</summary>
    [DataField]
    public float ExtendMinutes = 5f;

    /// <summary>Standing a word put in by one contractor earns with another.</summary>
    [DataField]
    public int WordStanding = 200;

    /// <summary>Standing a mentor earns besides their own for finishing a job with a newcomer in the crew.</summary>
    [DataField]
    public int MentorGain = 100;

    /// <summary>Share the contractor short of hands takes off at its station for those who have worked for it this shift.</summary>
    [DataField]
    public float ShortHandedDiscount = 0.1f;

    /// <summary>Share the station with a sale day takes off its vending machines for everyone this shift.</summary>
    [DataField]
    public float SaleDiscount = 0.15f;

    /// <summary>Share added to a newcomer's pay for their first contract each shift.</summary>
    [DataField]
    public float NewcomerPay = 0.25f;

    /// <summary>How many contractors pay a character a retainer each shift, the largest first; the rest pay none.</summary>
    [DataField]
    public int RetainerContractors = 1;
}

/// <summary>A rank with a contractor and what it opens.</summary>
[DataDefinition]
public sealed partial class WGContractRank
{
    [DataField(required: true)]
    public LocId Name;

    /// <summary>The standing it holds from.</summary>
    [DataField]
    public int From;

    /// <summary>The highest tier of the contractor's work it may take; none at 0.</summary>
    [DataField]
    public int Tier;

    /// <summary>Share added to the holder's pay for the contractor's work.</summary>
    [DataField]
    public float Pay;

    /// <summary>Whether the contractor waives its deposits.</summary>
    [DataField]
    public bool NoDeposit;

    /// <summary>Whether the contractor shows its new offers to this rank before anyone else.</summary>
    [DataField]
    public bool FirstLook;

    /// <summary>Share taken off the contractor's prices; below 0 a surcharge.</summary>
    [DataField]
    public float Discount;

    /// <summary>Whether the contractor's station turns this rank away, where the contractor refuses anyone; elsewhere it pays the rank's surcharge.</summary>
    [DataField]
    public bool Refused;

    /// <summary>Whether this rank earns a mentor's standing for a job with a newcomer in the crew.</summary>
    [DataField]
    public bool Mentor;

    /// <summary>Whether this rank counts as a newcomer a mentor may bring along.</summary>
    [DataField]
    public bool Newcomer;

    /// <summary>Thalers the contractor pays this rank at the start of each shift.</summary>
    [DataField]
    public int Retainer;

    /// <summary>Share added to what this rank's pallet sales at the contractor's station pay, for goods that aren't trade crates.</summary>
    [DataField]
    public float BuyBack;
}
