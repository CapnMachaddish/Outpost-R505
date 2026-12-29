using Content.Shared._Shitmed.Targeting;
using Content.Shared.FixedPoint;

namespace Content.Server._WG.Chimera;

/// <summary>A flesh tick that leaps onto a host, latches to a body part and drains it.</summary>
[RegisterComponent]
public sealed partial class WGFleshTickComponent : Component
{
    [DataField]
    public float LeapRange = 3f;

    [DataField]
    public float LeapSpeed = 8f;

    [DataField]
    public float LeapCooldown = 4f;

    [DataField]
    public float PulseInterval = 2f;

    [DataField]
    public FixedPoint2 InjectionAmount = FixedPoint2.New(0.5);

    /// <summary>Units of letoferol in the host's blood, of either kind, from which a tick injects less.</summary>
    [DataField]
    public FixedPoint2 SaturatedAt = FixedPoint2.New(5);

    /// <summary>The share of <see cref="InjectionAmount"/> injected into a host at <see cref="SaturatedAt"/> or above.</summary>
    [DataField]
    public float SaturatedInjection = 0.5f;

    /// <summary>How long it takes to pull a latched tick off by hand.</summary>
    [DataField]
    public TimeSpan PullOffDelay = TimeSpan.FromSeconds(1.5);

    [DataField]
    public FixedPoint2 BloodDrain = FixedPoint2.New(1);

    [DataField]
    public FixedPoint2 BruteDamage = FixedPoint2.New(1);

    [DataField]
    public int MaxTicksPerHost = 3;

    /// <summary>How far from the middle of its host a latched tick sits. The ticks on one host spread out around it.</summary>
    [DataField]
    public float LatchedDistance = 0.2f;

    /// <summary>How far from its host a tick is put down when pulled off by hand.</summary>
    [DataField]
    public float PutDownDistance = 0.8f;

    [DataField]
    public float RetirementTime = 120f;

    [DataField]
    public float RetirementPlayerRange = 96f;

    [ViewVariables]
    public EntityUid? Host;

    [ViewVariables]
    public TargetBodyPart? TargetPart;

    [ViewVariables]
    public TimeSpan SpawnedAt;

    [ViewVariables]
    public TimeSpan NextLeap;

    [ViewVariables]
    public TimeSpan ResumeBitingAt;

    [ViewVariables]
    public TimeSpan NextPulse;

    [ViewVariables]
    public TimeSpan NextHuntSound;

    [ViewVariables]
    public bool Leaping;

    /// <summary>Until when the tick's own leap can still bring it down; that landing does no fall damage.</summary>
    [ViewVariables]
    public TimeSpan LeapLandsBy;

    [ViewVariables]
    public bool ProtectedFromRetirement;

    [ViewVariables]
    public bool DeathSoundPlayed;
}
