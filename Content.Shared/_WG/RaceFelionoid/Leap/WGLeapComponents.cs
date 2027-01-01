using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceFelionoid.Leap;

/// <summary>A big cat, able to stalk someone and leap onto them on bare paws. The numbers are the server's.</summary>
[RegisterComponent]
public sealed partial class WGStalkerComponent : Component
{
    /// <summary>The action that crouches, and used again on the same prey leaps. Its use delay is the wait after a leap.</summary>
    [DataField]
    public EntProtoId Action = "WGActionStalkLeap";

    /// <summary>How far off prey can be to start stalking it, in tiles. Prey that gets further away is lost.</summary>
    [DataField]
    public float SightRange = 10f;

    /// <summary>How long it has to crouch before it can leap.</summary>
    [DataField]
    public TimeSpan CrouchTime = TimeSpan.FromSeconds(2);

    /// <summary>How long it can stay crouched in all.</summary>
    [DataField]
    public TimeSpan StalkTime = TimeSpan.FromSeconds(12);

    /// <summary>The wait after standing up again without a leap.</summary>
    [DataField]
    public TimeSpan RestTime = TimeSpan.FromSeconds(5);

    /// <summary>How far a leap goes, in tiles.</summary>
    [DataField]
    public float LeapRange = 4f;

    /// <summary>Speed in the air, in tiles a second.</summary>
    [DataField]
    public float LeapSpeed = 9f;

    [DataField]
    public float Stamina = 40f;

    /// <summary>How far the prey may have moved from where it stood and still be caught, in tiles.</summary>
    [DataField]
    public float CatchRange = 0.75f;

    [DataField]
    public TimeSpan PinTime = TimeSpan.FromSeconds(2);

    /// <summary>How long nobody can pin the same prey again, from the end of a pin.</summary>
    [DataField]
    public TimeSpan PinRest = TimeSpan.FromSeconds(30);

    /// <summary>How long a miss leaves the cat on the floor.</summary>
    [DataField]
    public TimeSpan MissTime = TimeSpan.FromSeconds(1);

    /// <summary>The heaviest body that can be pinned, in kilograms. A Human is 71, a Diona 115 and a reindeer 145.</summary>
    [DataField]
    public float MaxPreyMass = 150f;

    /// <summary>The most damage a beast can take before it dies and still be pinned. A reindeer takes 200, a direbear 220.</summary>
    [DataField]
    public float MaxPreyHealth = 200f;

    /// <summary>Outer clothing that slows its wearer to less than this share is too heavy.</summary>
    [DataField]
    public float LightestDrag = 0.85f;

    [DataField]
    public SoundSpecifier? LeapSound;

    [ViewVariables]
    public EntityUid? ActionEntity;
}

/// <summary>On a cat that is crouched and creeping up on someone.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGStalkingComponent : Component
{
    /// <summary>The share of its speed it creeps at.</summary>
    [DataField, AutoNetworkedField]
    public float Speed = 0.5f;

    /// <summary>Who it has its eyes on. Server only, as are the rest.</summary>
    [ViewVariables]
    public EntityUid Prey;

    [ViewVariables]
    public TimeSpan ReadyAt;

    [ViewVariables]
    public TimeSpan EndsAt;

    [ViewVariables]
    public TimeSpan NextLook;

    /// <summary>It was told that it can leap now.</summary>
    [ViewVariables]
    public bool ToldReady;

    /// <summary>Everyone who has been shown what is going on.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Warned = new();
}

/// <summary>On a cat in the middle of a leap. What it leaps at is the server's.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGLeapingComponent : Component
{
    [ViewVariables]
    public EntityUid Prey;

    /// <summary>Where the prey stood when the leap began.</summary>
    [ViewVariables]
    public EntityCoordinates Spot;

    /// <summary>Where the cat comes down, just short of that.</summary>
    [ViewVariables]
    public EntityCoordinates End;

    /// <summary>When it is down at the latest, however the flight ended.</summary>
    [ViewVariables]
    public TimeSpan LandBy;
}

/// <summary>On a cat that holds someone down.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPinningComponent : Component
{
    /// <summary>It holds a person, which takes both hands: it can't hit, use or pick up anything until it lets go.</summary>
    [DataField, AutoNetworkedField]
    public bool HandsFull;

    [ViewVariables]
    public EntityUid Prey;

    /// <summary>When it lets go, whatever has become of the prey.</summary>
    [ViewVariables]
    public TimeSpan EndsAt;
}

/// <summary>On someone who is held down, and for a while after, when they can't be pinned again.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGPinnedComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Held;

    [ViewVariables]
    public EntityUid By;

    [ViewVariables]
    public TimeSpan HeldUntil;

    [ViewVariables]
    public TimeSpan SafeUntil;

    /// <summary>When the stun and the knockdown of this pin run out, so that letting go early ends no others.</summary>
    [ViewVariables]
    public TimeSpan? StunEnd;

    [ViewVariables]
    public TimeSpan? KnockdownEnd;
}

/// <summary>Raised on a cat that picks its prey, and again to leap onto it.</summary>
public sealed partial class WGStalkLeapActionEvent : EntityTargetActionEvent;
