namespace Content.Server._WG.Numob;

/// <summary>
/// What a mob knows about its own body and gear (<see cref="MobSelfSystem"/>): one set of facts its plans, jobs and
/// needs read, worked out when something changes or the facts have gone stale.
/// </summary>
[RegisterComponent, Access(typeof(MobSelfSystem))]
public sealed partial class MobSelfComponent : Component
{
    /// <summary>How long the facts stand before they are worked out again. Air and light have no change events.</summary>
    [DataField]
    public TimeSpan Refresh = TimeSpan.FromSeconds(1);

    /// <summary>Hurt, 0 to 1, at or above which the mob counts as hurt, then badly hurt.</summary>
    [DataField]
    public float HurtAt = 0.3f;

    [DataField]
    public float BadlyHurtAt = 0.7f;

    /// <summary>Foul air the mob still counts as breathable, as a share.</summary>
    [DataField]
    public float FoulAir = 0.1f;

    [ViewVariables]
    public MobAbility Abilities;

    [ViewVariables]
    public MobHurtBand Hurt;

    [ViewVariables]
    public TimeSpan Until;
}

/// <summary>Things a mob's body and gear let it do right now.</summary>
[Flags]
public enum MobAbility : ushort
{
    None = 0,

    /// <summary>Has a hand to use.</summary>
    Hands = 1 << 0,

    /// <summary>Has an empty hand.</summary>
    FreeHand = 1 << 1,

    /// <summary>Can walk: up, awake and not held.</summary>
    Walks = 1 << 2,

    /// <summary>Has light enough for its eyes where it stands.</summary>
    Sees = 1 << 3,

    /// <summary>Breathes where it stands: good air, working internals or no need of air.</summary>
    Breathes = 1 << 4,

    /// <summary>Sealed against vacuum: suit, helmet and tank.</summary>
    Sealed = 1 << 5,

    /// <summary>Can move with no floor under it.</summary>
    SpaceMoves = 1 << 6,

    /// <summary>Has a weapon to hand.</summary>
    Armed = 1 << 7,

    /// <summary>Pulls something along.</summary>
    Burdened = 1 << 8,
}

/// <summary>How hurt a mob is, in the steps its choices turn on.</summary>
public enum MobHurtBand : byte
{
    Fine,
    Hurt,
    BadlyHurt,
    Down,
}
