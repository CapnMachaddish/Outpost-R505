using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>Lets a mob fetch what meets a need it posted, such as a prying tool for a dead door (<see cref="MobNeedSystem"/>).</summary>
[RegisterComponent, Access(typeof(MobNeedSystem))]
public sealed partial class MobNeedsComponent : Component
{
    /// <summary>How long a posted need stands before the mob lets it go.</summary>
    [DataField]
    public TimeSpan PostTime = TimeSpan.FromSeconds(30);

    [ViewVariables]
    public List<MobPostedNeed> Posted = new();

    /// <summary>How long a means is left alone after a fetch by it failed.</summary>
    [DataField]
    public TimeSpan MeansHold = TimeSpan.FromSeconds(60);

    /// <summary>How many tiles nearer another item has to be before the mob drops the one it is fetching for it.</summary>
    [DataField]
    public float SwitchMargin = 5f;

    /// <summary>The need the mob's current fetch is for, with the item, the means and what the need is about.</summary>
    [ViewVariables]
    public ProtoId<MobNeedPrototype>? Fetching;

    [ViewVariables]
    public EntityUid? FetchingItem;

    [ViewVariables]
    public int FetchingMeans;

    [ViewVariables]
    public EntityUid? FetchingTarget;
}

/// <summary>A need the mob has to fetch for, with what it is about and when it lapses.</summary>
public readonly record struct MobPostedNeed(ProtoId<MobNeedPrototype> Need, EntityUid? Target, TimeSpan Until);
