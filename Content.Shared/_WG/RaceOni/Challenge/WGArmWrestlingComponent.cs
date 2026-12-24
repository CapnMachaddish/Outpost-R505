using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.RaceOni.Challenge;

/// <summary>
/// One of two people arm wrestling. Each holds a grip between 0 and 1 that rises while they push and sinks while they
/// don't, and scores for the time it spends in a moving band. The band is the same for both.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(WGArmWrestlingSystem))]
public sealed partial class WGArmWrestlingComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Opponent;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Start;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan End;

    /// <summary>Where in its course the band begins.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Phase;

    /// <summary>Whether they are pushing now.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Pushing;

    [ViewVariables, AutoNetworkedField]
    public float Grip = 0.5f;

    [ViewVariables, AutoNetworkedField]
    public float Speed;

    /// <summary>Seconds their grip has been in the band.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Score;

    /// <summary>They let go, which loses it.</summary>
    [ViewVariables]
    public bool Yielded;
}

/// <summary>A player pushes, or stops pushing.</summary>
[Serializable, NetSerializable]
public sealed class WGArmWrestlePushEvent(bool pushing) : EntityEventArgs
{
    public readonly bool Pushing = pushing;
}

/// <summary>A player lets go.</summary>
[Serializable, NetSerializable]
public sealed class WGArmWrestleYieldEvent : EntityEventArgs;
