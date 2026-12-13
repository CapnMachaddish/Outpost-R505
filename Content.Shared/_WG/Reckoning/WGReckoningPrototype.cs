using Content.Shared._Mono.Company;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Reckoning;

/// <summary>How one side reckons time: the year on its PDAs, a dated ID line, and the papers it issues.</summary>
[Prototype("wgReckoning")]
public sealed partial class WGReckoningPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Members of these companies keep this reckoning.</summary>
    [DataField]
    public List<ProtoId<CompanyPrototype>> Companies = new();

    /// <summary>Whether everyone whose company has no reckoning of its own keeps this one.</summary>
    [DataField]
    public bool Fallback;

    /// <summary>The year this reckoning says it is. The day and month are today's.</summary>
    [DataField(required: true)]
    public int Year;

    /// <summary>The line an ID card of this reckoning shows when examined closely. It is given a "year".</summary>
    [DataField]
    public LocId? IdLine;

    /// <summary>The first and last year an ID card's line may carry, one picked for each card.</summary>
    [DataField]
    public Vector2i IdYears;

    /// <summary>Items put in the backpack of each member when they spawn.</summary>
    [DataField]
    public List<EntProtoId> Issue = new();
}
