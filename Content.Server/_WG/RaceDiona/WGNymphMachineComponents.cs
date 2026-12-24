using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>A nymph that can climb into a machine and talk out of it.</summary>
[RegisterComponent, Access(typeof(WGNymphMachineSystem))]
public sealed partial class WGMachineClimberComponent : Component
{
    [DataField]
    public TimeSpan ClimbTime = TimeSpan.FromSeconds(5);

    /// <summary>How long someone shakes the machine before the nymph falls out, and how long it lies there dazed.</summary>
    [DataField]
    public TimeSpan ShakeTime = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan Daze = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan RattleTime = TimeSpan.FromSeconds(1);

    [DataField]
    public EntProtoId RattleAction = "WGActionRattleMachine";

    [DataField]
    public EntProtoId LeaveAction = "WGActionLeaveMachine";

    [DataField]
    public SoundSpecifier ClimbSound = new SoundCollectionSpecifier("storageRustle");

    [DataField]
    public SoundSpecifier RattleSound = new SoundCollectionSpecifier("FenceRattle");
}

/// <summary>A nymph inside a machine. It speaks with the machine's voice and can touch nothing.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGNymphMachineSystem))]
public sealed partial class WGInMachineComponent : Component
{
    [ViewVariables]
    public EntityUid Machine;

    /// <summary>Where it stood when it climbed in, which is where it comes out again.</summary>
    [ViewVariables]
    public EntityCoordinates Door;

    [ViewVariables]
    public EntityUid? RattleActionEntity;

    [ViewVariables]
    public EntityUid? LeaveActionEntity;
}

/// <summary>A machine with a nymph in it.</summary>
[RegisterComponent, UnsavedComponent, Access(typeof(WGNymphMachineSystem))]
public sealed partial class WGHauntedMachineComponent : Component
{
    /// <summary>Holds the nymph in a machine that has no hollow of its own.</summary>
    public const string Hollow = "wg-nymph-hollow";

    [ViewVariables]
    public EntityUid Nymph;

    /// <summary>When the machine stops rattling, if it is.</summary>
    [ViewVariables]
    public TimeSpan? StillAt;
}