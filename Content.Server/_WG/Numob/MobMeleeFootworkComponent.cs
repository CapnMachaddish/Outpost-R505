namespace Content.Server._WG.Numob;

/// <summary>Settings for how a melee mob moves around its target.</summary>
[RegisterComponent]
public sealed partial class MobMeleeFootworkComponent : Component
{
    /// <summary>How the mob moves between its attacks.</summary>
    [DataField]
    public MobFootworkStyle Style = MobFootworkStyle.Circle;

    /// <summary>Share of the weapon's range the mob keeps from its target between swings.</summary>
    [DataField]
    public float HoldFraction = 0.8f;

    /// <summary>Circle: closer to its target than this share of the weapon's range, the mob eases back out.</summary>
    [DataField]
    public float CrowdFraction = 0.45f;

    /// <summary>
    /// How far round the target from the other attacker a flanker has to be to count as opposite it, as the cosine
    /// of the angle between them. -1 is straight across.
    /// </summary>
    [DataField]
    public float OppositeDot = -0.7f;

    /// <summary>
    /// The same for a flanker that already holds its place, so a small step does not send it circling.
    /// </summary>
    [DataField]
    public float OppositeKeepDot = -0.35f;

    /// <summary>
    /// The share kept instead against a target that guards or is out of breath. The mob stops switching sides.
    /// </summary>
    [DataField]
    public float PressureFraction = 0.6f;

    /// <summary>Share of its swing's reach the mob closes to while it winds up a heavy attack.</summary>
    [DataField]
    public float WindupFraction = 0.6f;

    /// <summary>
    /// The mob keeps looking at its target while it moves around it or steps back, the way a player in combat mode
    /// does, and does not turn to where it walks.
    /// </summary>
    [DataField]
    public bool FaceTarget = true;

    /// <summary>The mob only keeps looking at a target this close. Farther out it runs facing where it goes.</summary>
    [DataField]
    public float FaceRange = 3f;

    /// <summary>
    /// How long the mob keeps its facing held after its footwork ends, so the next swing's footwork takes it over
    /// and the hold is not taken off and put back, and sent to clients, with every swing.
    /// </summary>
    [DataField]
    public TimeSpan FaceLinger = TimeSpan.FromSeconds(1.5);

    /// <summary>Seconds ahead of a moving target the mob steers at when out of reach. 0 chases its tile.</summary>
    [DataField]
    public float LeadTime = 0.4f;

    /// <summary>Shortest time before the mob picks the side it circles again.</summary>
    [DataField]
    public TimeSpan FlipMin = TimeSpan.FromSeconds(1.5);

    /// <summary>Longest time before the mob picks the side it circles again.</summary>
    [DataField]
    public TimeSpan FlipMax = TimeSpan.FromSeconds(3.5);

    /// <summary>Inside this many tiles of its hostile the mob walks, not runs. 0 always runs.</summary>
    [DataField]
    public float WalkRange;

    /// <summary>
    /// Circle: with someone else in melee on the same target within <see cref="FlankRange"/>, the mob circles away
    /// from them, so the two end up on opposite sides.
    /// </summary>
    [DataField]
    public bool FlankAllies;

    /// <summary>How far from the target another attacker counts for <see cref="FlankAllies"/>.</summary>
    [DataField]
    public float FlankRange = 3f;

    /// <summary>
    /// Against a target that stands still, holds no weapon and winds up no attack, the mob stands in front of it
    /// and attacks, whatever its style.
    /// </summary>
    [DataField]
    public bool StandAgainstPassive = true;

    /// <summary>How long before its weapon is ready the mob stops circling and turns in to face its target.</summary>
    [DataField]
    public TimeSpan SquareUp = TimeSpan.FromSeconds(0.3);

    /// <summary>How long the mob stands facing its target after a swing before it circles again.</summary>
    [DataField]
    public TimeSpan StrikeHold = TimeSpan.FromSeconds(0.15);
    /// <summary>Lunge: share of the weapon's range the mob waits at between attacks.</summary>
    [DataField]
    public float Standoff = 1.6f;

    /// <summary>Lunge: seconds the mob pulls back for after an attack.</summary>
    [DataField]
    public float RetreatTime = 0.8f;

    /// <summary>Lunge: shortest wait at the standoff distance before the next attack.</summary>
    [DataField]
    public float LungeMin = 0.3f;

    /// <summary>Lunge: longest wait at the standoff distance before the next attack.</summary>
    [DataField]
    public float LungeMax = 1.2f;

    /// <summary>Lunge: chance to pull back from a target whose heavy attack can no longer be stopped.</summary>
    [DataField]
    public float FlinchChance = 0.5f;

    /// <summary>The mob backs away from its target until this time.</summary>
    [ViewVariables]
    public TimeSpan GiveGroundUntil;

    /// <summary>How far from its target the mob backs away to.</summary>
    [ViewVariables]
    public float GiveGroundRange;

    /// <summary>Lunge: earliest time of the next attack.</summary>
    [ViewVariables]
    public TimeSpan NextLunge;

    /// <summary>Lunge: the weapon's next attack time when the mob last looked, to tell when it has attacked.</summary>
    [ViewVariables]
    public TimeSpan SeenAttack;

    /// <summary>Lunge: the start of the target's windup the mob last rolled a flinch for.</summary>
    [ViewVariables]
    public TimeSpan SeenWindup;
}

/// <summary>How a melee mob moves between its attacks.</summary>
public enum MobFootworkStyle : byte
{
    /// <summary>Stays in reach and circles the target.</summary>
    Circle,

    /// <summary>Waits out of reach, darts in to attack and pulls back.</summary>
    Lunge,

    /// <summary>Walks up, stops in front of the target and attacks. Never circles or backs off.</summary>
    Press,
}
