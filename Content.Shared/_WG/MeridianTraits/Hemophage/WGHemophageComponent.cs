using Content.Shared.Alert;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Tag;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.MeridianTraits.Hemophage;

/// <summary>
/// A body living off a pulsating tumor: it neither eats nor breathes, uses blood all the time and drinks it to keep
/// going. Added and removed by the tumor organ. Blood amounts are fractions of the bloodstream's normal volume, 300u in
/// a human, so a ratio of 1.5 is 450u.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGHemophageComponent : Component
{
    /// <summary>The tumor is dormant: little blood used, a slow and fragile body, no other powers.</summary>
    [DataField, AutoNetworkedField]
    public bool Dormant;

    /// <summary>The tumor puts up with ordinary food and drink.</summary>
    [DataField]
    public bool Masquerade;

    /// <summary>The body was built with its tumor, which has yet to spread through it.</summary>
    [ViewVariables]
    public bool Unsettled;

    /// <summary>Master of the House is on: the lungs breathe again, and a starving body regains blood.</summary>
    [DataField, AutoNetworkedField]
    public bool MasterOfTheHouse;

    /// <summary>The hunger stage the pool was last in.</summary>
    [DataField, AutoNetworkedField]
    public WGHemophageHunger Hunger = WGHemophageHunger.Fed;

    /// <summary>Hemokinetic Regeneration is on.</summary>
    [DataField]
    public bool Regenerating;

    [DataField] public float DormantSpeedMultiplier = 0.45f;
    [DataField] public float MasterSpeedMultiplier = 0.67f;

    /// <summary>Speed is multiplied by this while starving.</summary>
    [DataField] public float StarvingSpeedMultiplier = 0.85f;

    /// <summary>Brute, burn and toxin damage taken while dormant is multiplied by this.</summary>
    [DataField] public float DormantDamageMultiplier = 3f;

    /// <summary>Stamina damage taken while dormant is multiplied by this.</summary>
    [DataField] public float DormantStaminaMultiplier = 1.5f;

    /// <summary>The stamina crit threshold is multiplied by this under Master of the House.</summary>
    [DataField] public float MasterStaminaMultiplier = 0.5f;

    /// <summary>Blood held beyond a full bloodstream; it tops the bloodstream back up as it drains.</summary>
    [DataField]
    public FixedPoint2 Reserve;

    /// <summary>
    /// The most blood a hemophage can hold, bloodstream and reserve together: 1.79 bloodstreams, 535.7u. Written as
    /// Meridian's 1000u over its 560u bloodstream.
    /// </summary>
    [DataField] public float MaxRatio = 1000f / 560f;

    /// <summary>Blood at spawn: 430u, comfortably fed.</summary>
    [DataField] public float StartRatio = 430f / 300f;

    /// <summary>Sated from here up: 450u.</summary>
    [DataField] public float SatedRatio = 450f / 300f;

    /// <summary>Fed from here up to sated: 360u.</summary>
    [DataField] public float FedRatio = 360f / 300f;

    /// <summary>
    /// Hungry from here up to fed, the reserve nearly gone: 300u, one full bloodstream. Below it the hemophage is
    /// starving and the bloodstream itself falls.
    /// </summary>
    [DataField] public float HungryRatio = 1f;

    /// <summary>The tumor starves its host to death at or below this: 60u.</summary>
    [DataField] public float DeathRatio = 0.2f;

    /// <summary>Hemokinetic Regeneration and Clot fail below this: starving, at 300u.</summary>
    [DataField] public float PowerMinRatio = 1f;

    /// <summary>Below this the tumor convulses its host now and then, where others can see: 120u.</summary>
    [DataField] public float ConvulseRatio = 0.4f;

    /// <summary>Below this a drained victim looks pale.</summary>
    [DataField] public float PaleRatio = 0.7f;

    /// <summary>Humanoid species whose blood counts as an animal's, as a monkey's does in Meridian.</summary>
    [DataField]
    public HashSet<ProtoId<SpeciesPrototype>> LesserSpecies = new() { "Monkey", "Kobold" };

    /// <summary>
    /// Activity levels, from <c>WGActivitySystem.GetLevel</c>, at which <see cref="DrainPerMinute"/> is given: at rest,
    /// standing, walking, sprinting or fighting. The drain is interpolated between them.
    /// </summary>
    [DataField]
    public List<float> DrainLevels = new() { 0f, 0.1f, 0.4f, 1f };

    /// <summary>Blood used a minute at each of <see cref="DrainLevels"/>: 0.4u, 0.8u, 1.5u and 4u.</summary>
    [DataField]
    public List<float> DrainPerMinute = new() { 0.4f / 300f, 0.8f / 300f, 1.5f / 300f, 4f / 300f };

    /// <summary>
    /// The most blood used a minute whatever multiplies the drain, as a fraction of a normal bloodstream: 3.96u, the old
    /// flat drain, so the tumor never starves its host faster than it did. Written as the old rule, Meridian's full
    /// 1000u down to its 112u death line on a 560u bloodstream in 120 minutes.
    /// </summary>
    [DataField] public float DrainCeilingPerMinute = (1000f - 112f) / 560f / 120f;

    /// <summary>
    /// Drain owed but not yet taken, in units: the pool only moves in hundredths of a unit, so each second's fraction
    /// is carried to the next.
    /// </summary>
    [DataField] public float DrainCarry;

    [DataField] public float DormantDrainDivisor = 10f;

    /// <summary>Blood use is multiplied by this while satiated on a person's blood.</summary>
    [DataField] public float SatiatedDrainMultiplier = 0.5f;

    [DataField] public TimeSpan SatiatedDuration = TimeSpan.FromMinutes(30);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? SatiatedUntil;

    /// <summary>How long a living donor's blood's boon lasts.</summary>
    [DataField] public TimeSpan BoonDuration = TimeSpan.FromMinutes(20);

    /// <summary>How long a living donor's blood's cost lasts.</summary>
    [DataField] public TimeSpan CostDuration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Share of a blood meal's fill that bottled, injected, dripped or cooked blood gives: it never carries a boon or a
    /// cost. A meal that is not thin, universal globin, fills fully instead.
    /// </summary>
    [DataField] public float ThinFill = 0.6f;

    /// <summary>
    /// Blood regained per second under Master of the House while starving, as a fraction of a normal bloodstream:
    /// 0.134u a second, more than the tumor ever uses, so it holds the pool at a full bloodstream and no higher.
    /// Written as Meridian's 0.25u over its 560u bloodstream.
    /// </summary>
    [DataField] public float MasterRegenPerSecond = 0.25f / 560f;

    /// <summary>The most one bite drains, as a fraction of a normal bloodstream: 26.8u. Meridian's 50u over 560u.</summary>
    [DataField] public float BiteRatio = 50f / 560f;

    /// <summary>Share of the donor's chemicals a full bite carries over with the blood; a smaller drink carries less.</summary>
    [DataField] public float BiteChemicalShare = 0.1f;

    /// <summary>Reagents a bite leaves behind: the ones that turn a body into a fleshbeast.</summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> UnsiphonedReagents = new() { "Letoferol", "NaturalLetoferol" };

    [DataField] public TimeSpan BiteTime = TimeSpan.FromSeconds(3);

    /// <summary>Blood from a willing donor fills this much better than a bite's.</summary>
    [DataField] public float WillingYield = 1.1f;

    /// <summary>How long a donor carries the mark of a bite or a feed.</summary>
    [DataField] public TimeSpan BiteMarkDuration = TimeSpan.FromMinutes(10);

    /// <summary>Blood Hemokinetic Clot uses, as a fraction of a normal bloodstream: 26.8u. Meridian's 50u over 560u.</summary>
    [DataField] public float ClotCostRatio = 50f / 560f;

    /// <summary>
    /// Brute and burn each healed per second by Hemokinetic Regeneration, and wound severity of each closed. A quarter
    /// of Avali stasis's 2 a type, as it works on the move and has no time limit.
    /// </summary>
    [DataField] public float RegenPerSecond = 0.5f;

    /// <summary>Hemokinetic Regeneration heals at <see cref="RegenOverLimitMultiplier"/> from this much brute and burn together.</summary>
    [DataField] public float RegenDamageLimit = 50f;

    /// <summary>Hemokinetic Regeneration's rate past <see cref="RegenDamageLimit"/>.</summary>
    [DataField] public float RegenOverLimitMultiplier = 0.5f;

    /// <summary>
    /// Blood used for each point of damage healed by the tumor, as a fraction of a normal bloodstream: 0.134u.
    /// Meridian's 0.25u over 560u.
    /// </summary>
    [DataField] public float HealCostRatio = 0.25f / 560f;

    /// <summary>How long the tumor takes to mend the lungs after Master of the House ends short of breath.</summary>
    [DataField] public TimeSpan SlaveDuration = TimeSpan.FromSeconds(40);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? SlaveUntil;

    /// <summary>Asphyxiation healed per second while the tumor mends the lungs.</summary>
    [DataField]
    public float SlaveHealPerSecond;

    /// <summary>Drinks made at least this much of safe reagents or drinkable blood don't upset the tumor.</summary>
    [DataField] public float SafeDrinkRatio = 0.75f;

    /// <summary>Reagents besides blood that count towards a safe drink.</summary>
    [DataField]
    public HashSet<ProtoId<ReagentPrototype>> SafeReagents = new() { "Iron", "BloodyMary", "WGBloodshot", "WGTasteSuppressor" };

    /// <summary>Food the tumor accepts.</summary>
    [DataField] public ProtoId<TagPrototype> BloodyFoodTag = "WGBloodyFood";

    /// <summary>Upstream foods the tumor accepts that carry no tag.</summary>
    [DataField] public HashSet<EntProtoId> BloodyFoods = new() { "FoodBloodTomato" };

    /// <summary>Reagent whose presence in a victim spoils their blood.</summary>
    [DataField] public ProtoId<ReagentPrototype> RepellentReagent = "Allicin";

    [DataField] public ProtoId<AlertPrototype> BloodAlert = "WGHemophageBlood";
    [DataField] public ProtoId<AlertPrototype> SatedAlert = "WGHemophageSated";
    [DataField] public ProtoId<AlertPrototype> FedAlert = "WGHemophageFed";
    [DataField] public ProtoId<AlertPrototype> HungryAlert = "WGHemophageHungry";
    [DataField] public ProtoId<AlertPrototype> StarvingAlert = "WGHemophageStarving";
    [DataField] public ProtoId<AlertPrototype> SatiatedAlert = "WGHemophageSatiated";
    [DataField] public ProtoId<AlertPrototype> DormantAlert = "WGHemophageDormant";
    [DataField] public ProtoId<AlertPrototype> NauseaAlert = "WGHemophageNausea";
    [DataField] public ProtoId<AlertPrototype> MealAlert = "WGHemophageMeal";
    [DataField] public ProtoId<AlertPrototype> RegenAlert = "WGHemophageRegen";
    [DataField] public ProtoId<AlertPrototype> MasterAlert = "WGHemophageMaster";
    [DataField] public ProtoId<AlertPrototype> SlaveAlert = "WGHemophageSlave";

    [DataField] public EntProtoId DormantActionId = "WGActionHemophageDormant";
    [DataField] public EntProtoId RegenActionId = "WGActionHemophageRegen";
    [DataField] public EntProtoId ClotActionId = "WGActionHemophageClot";
    [DataField] public EntProtoId MasterActionId = "WGActionHemophageMaster";

    [DataField] public EntityUid? DormantAction;
    [DataField] public EntityUid? RegenAction;
    [DataField] public EntityUid? ClotAction;
    [DataField] public EntityUid? MasterAction;

    /// <summary>The factor the tumor currently applies to the stamina crit threshold.</summary>
    [DataField] public float AppliedStaminaFactor = 1f;

    /// <summary>The body was immune to breathing before the tumor, so the tumor never takes the immunity away.</summary>
    [DataField] public bool HadBreathingImmunity;

    [DataField] public bool RemovedHunger;
    [DataField] public bool RemovedThirst;

    /// <summary>Wounds closed by Hemokinetic Clot, reopened when their limb is hurt again.</summary>
    [DataField] public List<WGClottedWound> Clotted = new();

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;

    /// <summary>Until then blood metabolised by a corrupted liver helps wounds clot.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan BloodWarmthUntil;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextWarmthMessage;

    /// <summary>When the hungry or starving host next feels it.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextHungerMessage;

    /// <summary>How often a hungry or starving host feels it.</summary>
    [DataField] public TimeSpan HungerMessageInterval = TimeSpan.FromMinutes(3);

    /// <summary>When swallowed blood's taste is next told; a cup goes down over several ticks.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTasteMessage;

    [DataField] public TimeSpan TasteMessageInterval = TimeSpan.FromSeconds(10);

    /// <summary>A stand-in for Meridian's disgust: how sick the tumor's tastes have made the host.</summary>
    [DataField] public float Nausea;
    [DataField] public float NauseaDecayPerSecond = 0.5f;
    [DataField] public float NauseaMax = 100f;

    /// <summary>The nausea alert shows from here.</summary>
    [DataField] public float NauseaAlertLevel = 10f;

    /// <summary>Stutters and shakes from here.</summary>
    [DataField] public float NauseaGross = 25f;

    /// <summary>Nausea from food or drink the tumor rejects.</summary>
    [DataField] public float VileNausea = 40f;

    /// <summary>Nausea a masquerading tumor adds for each meal of ordinary food or drink it puts up with.</summary>
    [DataField] public float MasqueradeNausea = 10f;

    /// <summary>Satiating blood settles the stomach by this factor.</summary>
    [DataField] public float SatiatedNauseaMultiplier = 0.85f;

    /// <summary>Parcels added to this hemophage's mail, with their weights.</summary>
    [DataField]
    public Dictionary<EntProtoId, float> MailGoodies = new() { ["WGMailHemophageBlood"] = 1f };

    /// <summary>Wound bleeding is multiplied by this.</summary>
    [DataField]
    public float BleedMultiplier = 1.2f;
}

/// <summary>A wound Hemokinetic Clot closed, and what it takes to put it back.</summary>
[DataDefinition]
public sealed partial class WGClottedWound
{
    [DataField] public EntityUid Wound;
    [DataField] public EntityUid Part;
    [DataField] public FixedPoint2 BleedingSeverity;

    /// <summary>The limb's wound severity when it was clotted; any rise reopens the clot.</summary>
    [DataField] public FixedPoint2 PartSeverity;
}
