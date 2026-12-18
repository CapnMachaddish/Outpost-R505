namespace Content.Server._WG.Numob;

/// <summary>A gun mob's aim: reaction delay, miss chance falling with focus, bursts, holding fire for allies.</summary>
[RegisterComponent]
public sealed partial class MobAimComponent : Component
{
    /// <summary>Least seconds before the first shot at a new target.</summary>
    [DataField]
    public float ReactionMin = 0.4f;

    /// <summary>Most seconds before the first shot at a new target.</summary>
    [DataField]
    public float ReactionMax = 1.2f;

    /// <summary>Upper bound of a random delay, rolled once per mob, added to every reaction.</summary>
    [DataField]
    public float ReactionSpread;

    /// <summary>This mob's rolled extra reaction delay.</summary>
    [ViewVariables]
    public float? ReactionOffset;

    /// <summary>
    /// Seconds after any numob's bullet strikes the target in which this mob's aimed shots at it miss. 0 turns the
    /// rule off.
    /// </summary>
    [DataField]
    public float HitGap;

    /// <summary>The gap is multiplied by this against a target within <see cref="CloseRange"/>.</summary>
    [DataField]
    public float HitGapClose = 0.5f;

    /// <summary>
    /// The gap is multiplied by this against a target that faces away from the mob by more than
    /// <see cref="HitGapAwayAngle"/> degrees.
    /// </summary>
    [DataField]
    public float HitGapAway = 2f;

    [DataField]
    public float HitGapAwayAngle = 120f;

    /// <summary>The mob's first shot at a new target misses.</summary>
    [DataField]
    public bool FirstMiss;

    /// <summary>The target the mob has already fired its first shot at.</summary>
    [ViewVariables]
    public EntityUid? FirstShotAt;

    /// <summary>Miss chance with no focus.</summary>
    [DataField]
    public float MissStart = 0.9f;

    /// <summary>Miss chance at full focus.</summary>
    [DataField]
    public float MissEnd = 0.15f;

    /// <summary>Seconds of firing at a target in sight to reach full focus.</summary>
    [DataField]
    public float RampTime = 3f;

    /// <summary>Within this distance focus gets the full close bonus.</summary>
    [DataField]
    public float CloseRange = 3f;

    /// <summary>Extra focus rate within <see cref="CloseRange"/>, falling off with distance beyond it.</summary>
    [DataField]
    public float CloseRampBonus = 2f;

    /// <summary>Focus lost per second while not engaged.</summary>
    [DataField]
    public float FocusDecay = 0.25f;

    /// <summary>Added to the miss chance per unit of the target's speed.</summary>
    [DataField]
    public float SpeedPenalty = 0.05f;

    /// <summary>Added to the miss chance while the mob itself is moving.</summary>
    [DataField]
    public float MovingMiss = 0.15f;

    /// <summary>Added to the miss chance at full suppression.</summary>
    [DataField]
    public float SuppressedPenalty = 0.3f;

    /// <summary>Least seconds between semi-automatic shots, so a pistol isn't fired at its full rate. 0 for the gun's own rate.</summary>
    [DataField]
    public float SemiAutoInterval;
    /// <summary>
    /// Time after firing at where a hidden hostile was last seen before the mob does so again. Seeing the hostile
    /// in between ends the wait.
    /// </summary>
    [DataField]
    public TimeSpan BlindFireCooldown = TimeSpan.FromSeconds(12);

    /// <summary>When the mob may next fire at where a hidden hostile was last seen.</summary>
    [ViewVariables]
    public TimeSpan NextBlindFire;

    /// <summary>When the hostile had last been seen as the mob last fired at where it was.</summary>
    [ViewVariables]
    public TimeSpan BlindFireSeen;

    /// <summary>Focus the mob waits for before it fires on its last rounds, from 0 to 1.</summary>
    [DataField]
    public float LastAmmoFocus = 0.25f;

    /// <summary>Fewest shots in a burst.</summary>
    [DataField]
    public int BurstMin = 2;

    /// <summary>Most shots in a burst.</summary>
    [DataField]
    public int BurstMax = 5;

    /// <summary>Least seconds between bursts.</summary>
    [DataField]
    public float PauseMin = 0.5f;

    /// <summary>Most seconds between bursts.</summary>
    [DataField]
    public float PauseMax = 1.5f;

    /// <summary>Time between aim updates, and how long a shot is held when blocked.</summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.2);

    /// <summary>How long after losing sight of a hostile the mob may still suppress where it was.</summary>
    [DataField]
    public TimeSpan SuppressWindow = TimeSpan.FromSeconds(4);

    /// <summary>Scatter radius around the last seen position when suppressing a hidden hostile.</summary>
    [DataField]
    public float SuppressScatter = 1.5f;

    /// <summary>The most shots one suppression run fires.</summary>
    [DataField]
    public int SuppressRounds = 8;

    /// <summary>Least distance a missed shot lands from the aim point.</summary>
    [DataField]
    public float MissMin = 1f;

    /// <summary>Most distance a missed shot lands from the aim point.</summary>
    [DataField]
    public float MissMax = 2f;

    /// <summary>Least distance a suppressing shot lands from a visible hostile.</summary>
    [DataField]
    public float PressureMissMin = 1f;

    /// <summary>Most distance a suppressing shot lands from a visible hostile.</summary>
    [DataField]
    public float PressureMissMax = 2f;

    /// <summary>The most shots one run of fire around a visible hostile takes.</summary>
    [DataField]
    public int PressureRounds = 3;

    /// <summary>Wait after a shot fired around a visible hostile before the next run of them.</summary>
    [DataField]
    public TimeSpan PressureCooldown = TimeSpan.FromSeconds(6);

    /// <summary>Earliest time of the next run of fire around a visible hostile.</summary>
    [ViewVariables]
    public TimeSpan NextPressure;

    // Fire line checks of mobs with no aim settings use these defaults.
    public const float DefaultFireLineRange = 30f;
    public const float DefaultFireLineSpread = 5f;
    public const float DefaultFireLineBody = 0.45f;
    public const float DefaultFireLineLead = 0.3f;
    public const float DefaultFireLineContact = 0.85f;
    public const float DefaultFireLineMelee = 1.5f;

    /// <summary>Least length of the line checked for allies, however close the target.</summary>
    [DataField]
    public float FireLineRange = DefaultFireLineRange;

    /// <summary>Degrees the checked line widens by along its length.</summary>
    [DataField]
    public float FireLineSpread = DefaultFireLineSpread;

    /// <summary>Half the width of the checked line at the shooter, for an ally's body. 0 checks a thin ray.</summary>
    [DataField]
    public float FireLineBody = DefaultFireLineBody;

    /// <summary>Seconds of an ally's movement to predict when checking whether it steps into the line.</summary>
    [DataField]
    public float FireLineLead = DefaultFireLineLead;

    /// <summary>An ally this close to the shooter blocks the shot whatever the direction.</summary>
    [DataField]
    public float FireLineContact = DefaultFireLineContact;

    /// <summary>An ally this close to the aim point blocks the shot.</summary>
    [DataField]
    public float FireLineMelee = DefaultFireLineMelee;

    /// <summary>Seconds an ally has to block the shot before the mob moves for a clear line.</summary>
    [DataField]
    public float FireLineMoveAfter = 0.5f;

    /// <summary>From 0 to 1, how settled the aim is on the target.</summary>
    [ViewVariables]
    public float Focus;

    /// <summary>When focus was last updated.</summary>
    [ViewVariables]
    public TimeSpan FocusAt;

    /// <summary>The target focus was built on at the last update.</summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>Chance the next shot misses, from 0 to 1.</summary>
    [ViewVariables]
    public float MissChance;

    /// <summary>Shots left in the current burst.</summary>
    [ViewVariables]
    public int BurstLeft;

    /// <summary>Shots the mob has fired, counted so a caller can tell a fired shot from a refused one.</summary>
    [ViewVariables]
    public int Shots;

    /// <summary>The mob holds fire until this time between bursts.</summary>
    [ViewVariables]
    public TimeSpan PauseUntil;

    /// <summary>When the aim is next updated.</summary>
    [ViewVariables]
    public TimeSpan NextUpdate;

    /// <summary>The mob holds fire until this time because an ally was in the line.</summary>
    [ViewVariables]
    public TimeSpan FireLineBlockedUntil;

    /// <summary>Until when the line to <see cref="FireLineClearTarget"/> counts as clear of allies without a new check.</summary>
    [ViewVariables]
    public TimeSpan FireLineClearUntil;

    /// <summary>The target the clear line was checked against.</summary>
    [ViewVariables]
    public EntityUid? FireLineClearTarget;

    /// <summary>Start of the current run of blocked shots.</summary>
    [ViewVariables]
    public TimeSpan BlockedSince;

    /// <summary>When an ally last blocked a shot. Zero after a shot is fired.</summary>
    [ViewVariables]
    public TimeSpan BlockedAt;

    /// <summary>Until when shots at the current target can recheck crew protection without waiting again.</summary>
    [ViewVariables]
    public TimeSpan PassThroughUntil;
}
