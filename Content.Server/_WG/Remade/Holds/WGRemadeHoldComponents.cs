using Content.Shared.Alert;
using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Remade.Holds;

/// <summary>Why a Remade's pin on someone ended.</summary>
public enum WGHoldBreak : byte
{
    /// <summary>The Remade let go by itself: its time was up, or it was cut short.</summary>
    Released,

    /// <summary>The victim wrenched free.</summary>
    Struggled,

    /// <summary>Someone shoved the Remade off.</summary>
    Shoved,

    /// <summary>The Remade took too much damage to hold on.</summary>
    Hurt,

    /// <summary>The limb it held with was cut off.</summary>
    Severed,

    /// <summary>The two were dragged apart.</summary>
    Dragged,

    /// <summary>The Remade or its victim is dead or gone.</summary>
    Lost,
}

/// <summary>Raised broadcast when a Remade pins someone, so its pack can pile on.</summary>
[ByRefEvent]
public readonly record struct WGRemadePinnedEvent(EntityUid Holder, EntityUid Victim);

/// <summary>
/// Someone the Remade have hold of, or lately had: pinned on a limb, ridden, staggered, or lying helpless under them.
/// Everything the Remade do to a victim's movement goes through here, so it never compounds.
/// </summary>
[RegisterComponent]
public sealed partial class WGRemadeHeldComponent : Component
{
    /// <summary>The Remade with a limb through them. They can't walk, and keep their hands.</summary>
    [ViewVariables]
    public EntityUid? Pin;

    [ViewVariables]
    public TimeSpan PinnedAt;

    /// <summary>Fresh movement presses that wrench them free.</summary>
    [ViewVariables]
    public int TugsNeeded;

    [ViewVariables]
    public int Tugs;

    [ViewVariables]
    public TimeSpan NextTug;

    /// <summary>Remade clinging to them, and what each does to their speed.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, float> Riders = new();

    /// <summary>Staggers in force, each with its own slow and end. The harshest one still running is the one felt.</summary>
    [ViewVariables]
    public List<(float Slow, TimeSpan Until)> Staggers = new();

    /// <summary>The slow the victim's speed was last refreshed with, to tell when the harshest stagger changes.</summary>
    [ViewVariables]
    public float StaggerSlow = 1f;

    /// <summary>Nothing pins them again before this.</summary>
    [ViewVariables]
    public TimeSpan MercyUntil;

    /// <summary>Seconds of mercy the pin they are in gives when it ends, kept here in case the holder is gone by then.</summary>
    [ViewVariables]
    public float PinMercy = 5f;

    /// <summary>They're down and being fed on until this.</summary>
    [ViewVariables]
    public TimeSpan HelplessUntil;

    /// <summary>A Remade dragged them and let go: nothing drags them again before this.</summary>
    [ViewVariables]
    public TimeSpan NoDragUntil;

    /// <summary>When the swarm may next tear a piece off them.</summary>
    [ViewVariables]
    public TimeSpan NextTear;

    [ViewVariables]
    public TimeSpan NextScream;

    /// <summary>Pieces torn off them so far.</summary>
    [ViewVariables]
    public int Tears;
}

/// <summary>
/// Someone the Remade have been at: how many limbs they have taken, so that nobody is left with none. It outlasts
/// <see cref="WGRemadeHeldComponent"/>, which goes when they get free.
/// </summary>
[RegisterComponent]
public sealed partial class WGRemadeMauledComponent : Component
{
    /// <summary>Limbs the Remade have taken off them.</summary>
    [ViewVariables]
    public int Limbs;

    /// <summary>The most they lose to the Remade, from the last one that struck them.</summary>
    [ViewVariables]
    public int MaxLimbs = 2;

    /// <summary>Seconds the count is kept after the last limb, from the last one that struck them.</summary>
    [ViewVariables]
    public float Memory = 600f;

    /// <summary>Whether the hit they are taking now is a Remade's. Only that hit's severs count and can be refused.</summary>
    [ViewVariables]
    public bool HitByRemade;

    /// <summary>The tick of the hit <see cref="HitByRemade"/> describes.</summary>
    [ViewVariables]
    public GameTick HitTick;

    /// <summary>The count starts again after this.</summary>
    [ViewVariables]
    public TimeSpan ForgetAt;
}

/// <summary>A Remade with a limb through someone, or reeling from having it wrenched out. It can't strike meanwhile.</summary>
[RegisterComponent]
public sealed partial class WGRemadeHoldingComponent : Component
{
    [ViewVariables]
    public EntityUid? Victim;

    /// <summary>Seconds it reels when thrown off.</summary>
    [ViewVariables]
    public float Reel;

    /// <summary>Seconds its victim can't be pinned again afterwards.</summary>
    [ViewVariables]
    public float Mercy;

    [ViewVariables]
    public TimeSpan ReelUntil;

    /// <summary>How its last pin ended.</summary>
    [ViewVariables]
    public WGHoldBreak LastBreak;
}

/// <summary>
/// A Remade that feeds: it joins the others in tearing someone pinned or helpless apart. The numbers of the first one
/// found beside a victim are the ones used, and they all share <c>WGRemadeBase</c>'s.
/// </summary>
[RegisterComponent]
public sealed partial class WGRemadeFeederComponent : Component
{
    /// <summary>How close it has to be to a victim to join in.</summary>
    [DataField]
    public float Reach = 1.8f;

    /// <summary>Remade that have to be round someone pinned before they tear a limb off.</summary>
    [DataField]
    public int TearPack = 3;

    /// <summary>Remade that have to be round someone critical before they tear a limb off.</summary>
    [DataField]
    public int TearPackHelpless = 2;

    /// <summary>Seconds someone is pinned before the first limb can go.</summary>
    [DataField]
    public float TearAfter = 3.5f;

    /// <summary>Seconds between limbs.</summary>
    [DataField]
    public float TearEvery = 4f;

    /// <summary>Seconds a critical victim stays marked after a Remade last hit them.</summary>
    [DataField]
    public float HelplessTime = 6f;

    /// <summary>The most limbs the Remade take off one living victim, by tearing, by a maw or by their blows.</summary>
    [DataField]
    public int MaxLimbs = 2;

    /// <summary>Seconds after the last limb they took before a victim's count starts again.</summary>
    [DataField]
    public float LimbMemory = 600f;

    [DataField]
    public DamageSpecifier TearDamage = new();

    /// <summary>Bleeding each tear adds.</summary>
    [DataField]
    public float TearBleed = 6f;

    /// <summary>Units of the victim's blood each tear takes; the bloodstream spills it.</summary>
    [DataField]
    public float TearBlood = 12f;

    [DataField]
    public SoundSpecifier? TearSound = new SoundCollectionSpecifier("WGRemadeTear");

    /// <summary>A limb coming back out of someone, however the pin ended.</summary>
    [DataField]
    public SoundSpecifier? ReleaseSound = new SoundPathSpecifier("/Audio/_WG/Remade/combat/rip.ogg");

    /// <summary>What its blow adds when it lands on someone another Remade has hold of.</summary>
    [DataField]
    public DamageSpecifier OpportunityDamage = new();

    [DataField]
    public SoundSpecifier? StruggleSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg");

    [DataField]
    public ProtoId<AlertPrototype> HeldAlert = "WGRemadeHeld";
}
