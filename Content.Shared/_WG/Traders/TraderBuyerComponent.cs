using Content.Shared.Whitelist;

namespace Content.Shared._WG.Traders;

/// <summary>Lets a trader buy goods off the counter for cash. He pays less for each one he already has.</summary>
[RegisterComponent]
public sealed partial class TraderBuyerComponent : Component
{
    /// <summary>What he is short of. Goods go to the first entry they fit.</summary>
    [DataField(required: true)]
    public List<TraderWant> Wants = new();

    /// <summary>How much more he pays for the first than for the last he takes, as a share of the last one's price.</summary>
    [DataField]
    public float Eager = 1f;

    /// <summary>Hours until he has used up as many as he takes at most.</summary>
    [DataField]
    public float UseHours = 8f;

    /// <summary>What he has offered for what lies on the counter, until the customer answers.</summary>
    [ViewVariables]
    public int? Offered;

    /// <summary>What that is for. Only this changes hands.</summary>
    [ViewVariables]
    public List<TraderOffer> Goods = new();

    /// <summary>When he last used some up.</summary>
    [ViewVariables]
    public TimeSpan UsedAt;
}

/// <summary>So many of one thing on the counter that somebody would take, and for what in all.</summary>
/// <param name="Value">What the thing was worth when the offer was made.</param>
public readonly record struct TraderOffer(EntityUid Item, TraderWant Want, int Count, int Money, double Value);

/// <summary>A sort of goods somebody buys.</summary>
[DataDefinition]
public sealed partial class TraderWant
{
    /// <summary>What he calls it.</summary>
    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public EntityWhitelist Whitelist = new();

    /// <summary>How many he takes before he has enough. Each of a stack counts.</summary>
    [DataField]
    public int Most = 20;

    /// <summary>What he pays for the last of them, as a share of its appraised value.</summary>
    [DataField]
    public float Rate = 0.25f;

    /// <summary>How many he has now.</summary>
    [ViewVariables]
    public float Has;
}
