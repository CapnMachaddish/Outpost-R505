using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>Raised on a mob when a hostile's projectile flies past it.</summary>
[ByRefEvent]
public readonly record struct MobNearMissEvent(EntityUid Shooter);

/// <summary>Raised on a mob when it fires a gun.</summary>
[ByRefEvent]
public readonly record struct MobFiredEvent(GunComponent Gun);

/// <summary>Raised on a blocked shooter to check whether its rounds pass harmlessly through an ally.</summary>
[ByRefEvent]
public record struct MobShotPassesAllyEvent(EntityUid Ally, bool Passes = false);

/// <summary>Raised before local bark checks. A custom voice sets Result to whether it spoke, including false on cooldown.</summary>
[ByRefEvent]
public record struct MobBarkAttemptEvent(MobBarkKind Kind, bool? Result = null);

/// <summary>Raised on an item a mob considers using, with the search that found it. A handler sets cancelled to skip it.</summary>
[ByRefEvent]
public record struct MobItemCandidateEvent(EntityUid User, MobItemQuery Query, bool Cancelled = false);

/// <summary>
/// Raised on a mob as it senses, with the hostiles near enough to notice and the ones it already knows. A handler
/// with its own rules of engagement adds hostiles to the first and removes those it won't fight from both. One it
/// keeps track of but won't go after, such as a hostile it may only cover, goes in <paramref name="Held"/>: the mob
/// knows and watches it but never picks it as its hostile.
/// </summary>
[ByRefEvent]
public record struct MobSenseHostilesEvent(List<EntityUid> Hostiles, List<MobKnownHostile> Known, HashSet<EntityUid> Held)
{
    /// <summary>
    /// Set above zero to hold every hostile the pass doesn't see within this range, judged from the pass's own sight
    /// once it has looked, as a follower of a holding rally covers the way in.
    /// </summary>
    public float HoldUnseenRange;
}

/// <summary>
/// Raised on a mob once numob has put its traits' components on it, and again by
/// <see cref="NumobSystem.ReapplyTraits"/>, so a module can set per-mob values on them that no trait holds, such as
/// ammunition that never runs out.
/// </summary>
[ByRefEvent]
public readonly record struct MobTraitsAppliedEvent;

/// <summary>Raised on a mob just before numob takes its traits' components off, so modules drop what they hold for it.</summary>
[ByRefEvent]
public readonly record struct MobTraitsRemovedEvent;

/// <summary>
/// Raised on a mob each time numob starts running it: as it spawns, rises or rejoins. <see cref="First"/> is set the
/// first time, when a kit mob draws its kit.
/// </summary>
[ByRefEvent]
public readonly record struct MobActivatedEvent(bool First);

/// <summary>
/// Raised on a mob numob runs as it dies. It keeps its traits, and what it learned, to rise with; modules drop its fight
/// here: hostiles, threats, alerts, claims and flight.
/// </summary>
[ByRefEvent]
public readonly record struct MobStandDownEvent;

/// <summary>
/// Raised on a mob as numob plans its traits, so a module can add traits that depend on the mob, such as a crewman's
/// skill. They merge after the family's traits and before those named on its <see cref="NumobComponent"/>. A module
/// whose answer changes calls <see cref="NumobSystem.ReapplyTraits"/>.
/// </summary>
[ByRefEvent]
public readonly record struct MobCollectTraitsEvent(List<ProtoId<MobTraitPrototype>> Traits);

/// <summary>What a rule makes of a candidate hostile. Higher is stricter, and the strictest given wins.</summary>
public enum MobVerdict : byte
{
    /// <summary>Fought as numob would.</summary>
    Engage,

    /// <summary>Known and watched, but never picked as the mob's hostile (<see cref="MobSenseHostilesEvent.Held"/>).</summary>
    Hold,

    /// <summary>Left be: dropped from the pass and from the mob's known hostiles.</summary>
    Ignore,
}

/// <summary>
/// Raised broadcast once a sense pass for each hostile a mob with <see cref="MobRulesComponent"/> could fight, so any
/// module can add a rule of engagement without owning an event on the mob. A handler calls <see cref="Rule"/>; the
/// strictest verdict wins. A commanded attack target is never judged.
/// </summary>
[ByRefEvent]
public record struct MobJudgeHostileEvent(EntityUid Mob, EntityUid Target)
{
    /// <summary>The strictest verdict given so far.</summary>
    public MobVerdict Verdict { get; private set; }

    /// <summary>Gives a verdict, which counts only if it is stricter than the one so far.</summary>
    public void Rule(MobVerdict verdict)
    {
        if (verdict > Verdict)
            Verdict = verdict;
    }
}

/// <summary>
/// Raised on a mob whose gun is dry, to put it away somewhere of the module's own, such as the equipment slot it was
/// drawn from. With <see cref="Execute"/> false it only asks whether the module could; <see cref="Handled"/> answers.
/// </summary>
[ByRefEvent]
public record struct MobStowGunEvent(EntityUid Gun, bool Execute, bool Handled = false);

/// <summary>Raised on a listener before a report on the net reaches it; cancel when the listener can't receive it, such as a
/// crewman whose headset is off. Names the reported hostile and where it was.</summary>
[ByRefEvent]
public record struct MobCommsDeliverEvent(EntityUid Caller, MobCommsKind Kind, EntityUid Hostile, MapCoordinates Position,
    bool Cancelled = false);

/// <summary>
/// Raised on a mob after its report of a hostile went out over its comms, with the number of allies it reached,
/// so a module can voice it, as the crew say a radio line.
/// </summary>
[ByRefEvent]
public readonly record struct MobCommsSentEvent(EntityUid Hostile, MapCoordinates Position, MobCommsKind Kind, int Reached);

/// <summary>
/// Raised on a hostile with no mob state when numob asks whether it is worth fighting. A module sets
/// <see cref="Live"/> for a thing that stands for living foes, such as a vehicle with its crew inside.
/// </summary>
[ByRefEvent]
public record struct MobLiveTargetEvent(bool Live = false);

/// <summary>
/// Raised broadcast while a mob with <see cref="MobRulesComponent"/> plans a fight, for a module to decide whether it
/// may: set <see cref="Allowed"/>. Left unset, its <see cref="MobRulesComponent.Engagement"/> decides. An attack command
/// lets it fight without asking.
/// </summary>
[ByRefEvent]
public record struct MobMayFightEvent(EntityUid Mob, MobEngagement Engagement)
{
    public bool? Allowed;
}

/// <summary>
/// Raised broadcast when upstream retaliation would remember <see cref="Attacker"/> for hurting <see cref="Mob"/>; a
/// module that lets the attacker off, such as a ship crew's for its Boss, sets <see cref="Forgiven"/>.
/// </summary>
[ByRefEvent]
public record struct MobForgiveAttackerEvent(EntityUid Mob, EntityUid Attacker)
{
    public bool Forgiven;
}

/// <summary>
/// Raised broadcast to ask whether a mob takes orders from <see cref="Commander"/> (<see cref="MobOrdersSystem"/>); a
/// module whose mob answers to them sets <see cref="Allowed"/>.
/// </summary>
[ByRefEvent]
public record struct MobOrderAuthorityEvent(EntityUid Mob, EntityUid Commander)
{
    public bool Allowed;
}

/// <summary>
/// Raised broadcast when <see cref="Giver"/> uses <see cref="Item"/> on a numob mob (<see cref="MobOfferSystem"/>). A
/// module that takes the offer, as payment, a hire or food, does what it does with the item and sets
/// <see cref="Handled"/>.
/// </summary>
[ByRefEvent]
public record struct MobOfferEvent(EntityUid Mob, EntityUid Giver, EntityUid Item)
{
    public bool Handled;
}

/// <summary>Raised when a bullet fired by a numob strikes a mob.</summary>
[ByRefEvent]
public readonly record struct MobShotHitEvent(EntityUid Shooter, EntityUid Target);
