using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>Lets a mob find, take, use and throw items.</summary>
[RegisterComponent]
public sealed partial class MobItemUseComponent : Component
{
    /// <summary>Damage fractions at which to treat in contact, or when not under fire.</summary>
    [DataField] public float CombatTreatment = 0.35f;
    [DataField] public float SafeTreatment = 0.2f;

    /// <summary>How far the mob looks for items on the floor.</summary>
    [DataField]
    public float SearchRange = 6f;

    /// <summary>
    /// How far the mob goes to a supply point. 0 is any point in its home area, or on its home grid when it has no
    /// area. Below 0 it never uses one.
    /// </summary>
    [DataField]
    public float SupplyRange;

    /// <summary>How long before a failed item search is tried again.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(1.5);

    /// <summary>How long the mob skips an item it failed to take or use.</summary>
    [DataField]
    public TimeSpan RejectTime = TimeSpan.FromSeconds(20);

    /// <summary>Whether the mob treats its own wounds in a fight, with medicine it carries or finds.</summary>
    [DataField]
    public bool Treats = true;

    /// <summary>The least time from one treatment of its own wounds to the next.</summary>
    [DataField]
    public TimeSpan TreatGap;

    /// <summary>Whether the mob treats its own wounds out of a fight with carried or nearby medicine.</summary>
    [DataField]
    public bool TreatsCalm;

    /// <summary>The least time from one treatment of its own wounds out of a fight to the next.</summary>
    [DataField]
    public TimeSpan CalmTreatGap = TimeSpan.FromSeconds(8);

    /// <summary>
    /// When no carried or nearby medicine helps outside combat, use the first suitable supply from this list off the map.
    /// </summary>
    [DataField]
    public List<EntProtoId> ConjureTreatment = new();

    /// <summary>
    /// Whether the conjure cheat first ties off a limb whose bleed no dressing stops, as a tourniquet does.
    /// </summary>
    [DataField]
    public bool ConjureTourniquet;

    /// <summary>How many times in a row the mob sets off for the same item before it skips it for a while.</summary>
    [DataField]
    public int SeekTries = 3;

    /// <summary>How long the mob skips an item, or the supply point holding it, that it could not get to.</summary>
    [DataField]
    public TimeSpan SeekRejectTime = TimeSpan.FromSeconds(120);

    /// <summary>How long a failed or empty search for treatment for itself marks the mob as unable to help itself.</summary>
    [DataField]
    public TimeSpan SelfCareFailTime = TimeSpan.FromSeconds(30);

    /// <summary>Until when the mob's own treatment counts as failing (<see cref="SelfCareFailTime"/>).</summary>
    [ViewVariables]
    public TimeSpan SelfCareFailedUntil;

    /// <summary>The item the mob last set off for, and how many times in a row.</summary>
    [ViewVariables]
    public EntityUid? Seeking;

    [ViewVariables]
    public int SeekCount;

    /// <summary>How close to an item a route must end for the item to count as reachable.</summary>
    [DataField]
    public float ReachRange = 1.5f;

    /// <summary>How long a route found to an item is trusted before it is checked again.</summary>
    [DataField]
    public TimeSpan ReachCheckTime = TimeSpan.FromSeconds(10);

    /// <summary>The item the mob last found a route to, and until when that holds.</summary>
    [ViewVariables]
    public EntityUid? Reached;

    [ViewVariables]
    public TimeSpan ReachedUntil;

    /// <summary>When the mob may next treat its own wounds.</summary>
    [ViewVariables]
    public TimeSpan NextTreat;

    /// <summary>When the mob may next treat its own wounds out of a fight.</summary>
    [ViewVariables]
    public TimeSpan NextCalmTreat;

    /// <summary>
    /// The total damage the last conjured treatment left unchanged. No conjured treatment is planned again until the
    /// damage changes.
    /// </summary>
    [ViewVariables]
    public FixedPoint2? FutileDamage;
}

/// <summary>Where an item search looks, checked in this order.</summary>
[Flags]
public enum MobItemSources : byte
{
    None = 0,

    /// <summary>The mob's hands.</summary>
    Held = 1 << 0,

    /// <summary>What the mob wears, and bags in it two levels deep.</summary>
    Worn = 1 << 1,

    /// <summary>The nearest loose item in sight, within the mob's search range. Needs <see cref="MobItemUseComponent"/>.</summary>
    Ground = 1 << 2,

    /// <summary>With <see cref="Ground"/>, also inside loose bags and boxes lying about, such as a toolbox on a table.</summary>
    Storage = 1 << 3,

    /// <summary>With <see cref="Ground"/>, also the kit of a downed or dead ally.</summary>
    Fallen = 1 << 4,

    Carried = Held | Worn,
    All = Held | Worn | Ground,

    /// <summary>Everywhere a player would look for something that does the job.</summary>
    Anywhere = All | Storage | Fallen,
}
