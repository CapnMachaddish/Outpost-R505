using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>Morale states, from best to worst.</summary>
public enum MobMoraleState : byte
{
    Steady,
    Cover,
    Regroup,
    Flee,
    Surrender,
}

/// <summary>Morale score and state for a mob, built from allies, hostiles, damage, suppression and deaths.</summary>
[RegisterComponent]
public sealed partial class MobMoraleComponent : Component
{
    /// <summary>Morale before any bonus or penalty.</summary>
    [DataField]
    public float Base = 0.7f;

    /// <summary>Morale per ally the mob senses, up to <see cref="MaxAllies"/>.</summary>
    [DataField]
    public float AllyBonus = 0.1f;

    /// <summary>Most allies that count towards <see cref="AllyBonus"/>.</summary>
    [DataField]
    public int MaxAllies = 3;

    /// <summary>Morale lost per hostile beyond the mob's own side, up to <see cref="MaxOutnumbered"/>.</summary>
    [DataField]
    public float OutnumberedPenalty;

    /// <summary>Most extra hostiles that count towards <see cref="OutnumberedPenalty"/>.</summary>
    [DataField]
    public int MaxOutnumbered = 4;

    /// <summary>Morale lost at full incapacitation damage, scaled by the damage share.</summary>
    [DataField]
    public float DamagePenalty = 0.6f;

    /// <summary>Morale lost at full suppression.</summary>
    [DataField]
    public float SuppressionPenalty = 0.3f;

    /// <summary>Morale lost when the mob sees an ally die, fading over <see cref="AllyDeathMemory"/>.</summary>
    [DataField]
    public float AllyDeathPenalty = 0.25f;

    /// <summary>How long the ally death penalty takes to fade out.</summary>
    [DataField]
    public TimeSpan AllyDeathMemory = TimeSpan.FromSeconds(20);

    /// <summary>How far away an ally's death still counts.</summary>
    [DataField]
    public float AllyDeathRange = 10f;

    /// <summary>Suppression added by a shot that misses close by.</summary>
    [DataField]
    public float NearMissGain = 0.15f;

    /// <summary>Suppression added when another entity damages the mob.</summary>
    [DataField]
    public float DamageGain = 0.3f;

    /// <summary>Suppression added when the mob sees an ally die.</summary>
    [DataField]
    public float AllyDeathGain = 0.5f;

    /// <summary>Suppression lost per second once <see cref="SuppressionHold"/> has passed.</summary>
    [DataField]
    public float SuppressionDecay = 0.25f;

    /// <summary>How long suppression stays at its peak before it decays.</summary>
    [DataField]
    public TimeSpan SuppressionHold = TimeSpan.FromSeconds(1);

    /// <summary>Suppression that sends the mob to cover. 0 turns cover off.</summary>
    [DataField]
    public float CoverAbove = 0.5f;

    /// <summary>Suppression below which a mob in cover leaves it.</summary>
    [DataField]
    public float CoverExit = 0.25f;

    /// <summary>Morale below which a mob with allies regroups. 0 or less turns regrouping off.</summary>
    [DataField]
    public float RegroupBelow = 0.4f;

    /// <summary>Morale below which the mob flees. 0 or less turns fleeing on morale off; a rout, a hive withdrawal or a wary mob's flight still sends it.</summary>
    [DataField]
    public float FleeBelow = 0.2f;

    /// <summary>Extra morale a regrouping or fleeing mob needs to leave that state.</summary>
    [DataField]
    public float RecoverMargin = 0.15f;

    /// <summary>Shortest time in a state before the mob moves to a better one.</summary>
    [DataField]
    public TimeSpan MinHold = TimeSpan.FromSeconds(2);

    /// <summary>A mob that flees only because its squad routs waits a random time up to this many seconds.</summary>
    [DataField]
    public float BreakStagger = 1.5f;

    /// <summary>When a mob waiting out <see cref="BreakStagger"/> flees. Zero when it is not waiting.</summary>
    [ViewVariables]
    public TimeSpan BreakAt;

    /// <summary>Longest time the mob flees before it rallies.</summary>
    [DataField]
    public TimeSpan FleeMax = TimeSpan.FromSeconds(15);

    /// <summary>How long a rallied mob can't flee.</summary>
    [DataField]
    public TimeSpan RallyTime = TimeSpan.FromSeconds(20);

    /// <summary>Suppression at its last peak, from 0 to 1.</summary>
    [ViewVariables]
    public float Suppression;

    /// <summary>When suppression last rose.</summary>
    [ViewVariables]
    public TimeSpan SuppressionAt;

    /// <summary>Ally death penalty as last set, before it fades.</summary>
    [ViewVariables]
    public float DeathPenalty;

    /// <summary>When the ally death penalty was last set.</summary>
    [ViewVariables]
    public TimeSpan DeathPenaltyAt;

    /// <summary>Morale gained at full squad confidence and lost at none. Nothing for a mob in no squad.</summary>
    [DataField]
    public float SquadWeight = 0.3f;

    /// <summary>Morale at the last update.</summary>
    [ViewVariables]
    public float Morale;

    /// <summary>The mob's morale state.</summary>
    [ViewVariables]
    public MobMoraleState State;

    /// <summary>When the mob entered its morale state.</summary>
    [ViewVariables]
    public TimeSpan StateSince;

    /// <summary>A rallied mob can't flee until this time.</summary>
    [ViewVariables]
    public TimeSpan RallyUntil;

    /// <summary>Morale bonus from the steadiest leader in range.</summary>
    [ViewVariables]
    public float Steadied;

    /// <summary>When <see cref="MobMoraleSystem"/> next reassesses the mob's morale.</summary>
    [ViewVariables]
    public TimeSpan NextAssess;

    /// <summary>When the mob next looks for a leader in range.</summary>
    [ViewVariables]
    public TimeSpan NextLeaderCheck;

    /// <summary>How far from its danger a fleeing mob runs before it stops and holds.</summary>
    [DataField]
    public float SafeDistance = 20f;

    /// <summary>Where a fleeing mob last knew its danger to be.</summary>
    [ViewVariables]
    public EntityCoordinates FleeFrom = EntityCoordinates.Invalid;

    /// <summary>Whether the mob gives up instead of only fleeing. Off for animals and suicidal mobs.</summary>
    [DataField]
    public bool CanSurrender;

    /// <summary>Morale below which a mob that can surrender does so.</summary>
    [DataField]
    public float SurrenderBelow = 0.05f;

    /// <summary>How long a surrendered mob waits with no hostile in sight and no threat before it gets up again.</summary>
    [DataField]
    public TimeSpan SurrenderRelease = TimeSpan.FromSeconds(30);

    /// <summary>When a surrendered mob last saw a hostile or felt a threat.</summary>
    [ViewVariables]
    public TimeSpan SurrenderDanger;

    /// <summary>
    /// How hurt, 0 to 1 toward going down, a mob must be before low morale makes it flee. A rout, a hive withdrawal or
    /// a wary mob's flight sends it however hurt it is.
    /// </summary>
    [DataField]
    public float FleeHurt = 0.25f;

    /// <summary>
    /// How hurt, 0 to 1 toward going down, a mob must be before it surrenders, however low its morale or its squad's.
    /// It gives up only near going down.
    /// </summary>
    [DataField]
    public float SurrenderHurt = 0.85f;

    /// <summary>A fleeing mob with a hostile in sight this close surrenders, as it can't get away.</summary>
    [DataField]
    public float SurrenderDistance = 4f;

    /// <summary>How far a surrendering mob throws a weapon it can't stow.</summary>
    [DataField]
    public float ThrowDistance = 2.5f;

    /// <summary>Hits while fleeing or surrendered, inside <see cref="LastStandWindow"/>, that start a last stand. 0 turns it off.</summary>
    [DataField]
    public int LastStandHits = 2;

    /// <summary>Time in which <see cref="LastStandHits"/> must land.</summary>
    [DataField]
    public TimeSpan LastStandWindow = TimeSpan.FromSeconds(6);

    /// <summary>Hits counted towards the last stand.</summary>
    [ViewVariables]
    public int FleeHits;

    /// <summary>When the first counted hit landed.</summary>
    [ViewVariables]
    public TimeSpan FleeHitsAt;

    /// <summary>The mob fights to the death and never flees, regroups or surrenders again.</summary>
    [ViewVariables]
    public bool LastStand;
}
