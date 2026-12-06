using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.BodyRig;

/// <summary>
/// On a humanoid whose custom body has poses, or loops with actions: what they are, their actions, the pose held and the
/// loops that play.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(BodyRigPoseSystem))]
public sealed partial class BodyRigPosesComponent : Component
{
    /// <summary>The body's poses, in order.</summary>
    [AutoNetworkedField]
    public List<BodyRigPoseInfo> Poses = new();

    /// <summary>The loops its player plays with actions, in order.</summary>
    [AutoNetworkedField]
    public List<BodyRigLoopInfo> Loops = new();

    /// <summary>When each of those was played, or null while it isn't.</summary>
    [AutoNetworkedField]
    public List<TimeSpan?> Playing = new();

    /// <summary>The actions that strike the poses, and after them those that play the loops, in the same order.</summary>
    [AutoNetworkedField]
    public List<EntityUid> Actions = new();

    /// <summary>The place of the pose held among <see cref="Poses"/>, or -1 for none.</summary>
    [AutoNetworkedField]
    public int Pose = -1;

    /// <summary>When it was struck.</summary>
    [AutoNetworkedField]
    public TimeSpan Start;
}

/// <summary>What the game needs to know of a pose without its art.</summary>
/// <param name="Name">What its player calls it, without what would be markup.</param>
/// <param name="Stays">Whether it is kept while the body moves or falls.</param>
/// <param name="Ends">How long after it was struck the body stands again by itself; null for never.</param>
[Serializable, NetSerializable]
public readonly record struct BodyRigPoseInfo(string Name, bool Stays, TimeSpan? Ends);

/// <summary>What the game needs to know of a loop with an action.</summary>
/// <param name="Name">What its player calls it, without what would be markup.</param>
/// <param name="Number">Its place among all the body's loops.</param>
/// <param name="Part">The part it belongs to, which plays one of its loops at a time.</param>
/// <param name="Ends">How long after it was played it stops by itself; null for never.</param>
[Serializable, NetSerializable]
public readonly record struct BodyRigLoopInfo(string Name, int Number, int Part, TimeSpan? Ends);

/// <summary>Strikes a pose of the body, or drops it if it is held already; for the loops the same.</summary>
public sealed partial class BodyRigPoseActionEvent : InstantActionEvent
{
    /// <summary>The pose's place among the body's. The loops with actions follow the poses.</summary>
    [DataField(required: true)]
    public int Pose;
}
