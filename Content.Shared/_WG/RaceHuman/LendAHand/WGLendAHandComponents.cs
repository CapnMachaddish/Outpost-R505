using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceHuman.LendAHand;

/// <summary>Lets its owner offer to hold things steady for someone, which makes that person's next job quicker.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGLendAHandComponent : Component
{
    /// <summary>What the job's length is multiplied by when both are the same race.</summary>
    [DataField]
    public float SameRaceMultiplier = 0.75f;

    /// <summary>What it is multiplied by when they are not.</summary>
    [DataField]
    public float OtherRaceMultiplier = 0.65f;

    /// <summary>The help never takes a job below this much of its normal time, counting every other speed bonus.</summary>
    [DataField]
    public float Floor = 0.5f;

    /// <summary>How close the two stay until the job begins, in tiles.</summary>
    [DataField]
    public float Range = 1.5f;

    /// <summary>How long the other player has to answer.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>How long the helper waits for a job to begin.</summary>
    [DataField]
    public TimeSpan WaitTime = TimeSpan.FromSeconds(60);

    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGLendAHandOffer";
}

/// <summary>Someone holds things steady for this person.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGHelpedComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Helper;

    [ViewVariables, AutoNetworkedField]
    public float Multiplier = 1f;

    [ViewVariables, AutoNetworkedField]
    public float Floor;

    /// <summary>The do-after being helped with, once one has begun.</summary>
    [ViewVariables, AutoNetworkedField]
    public ushort? Job;

    /// <summary>What the help multiplied that job's length by, after the floor.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Applied = 1f;
}

/// <summary>Why a helper stopped before the job was done. The two lines about it end in its name.</summary>
public enum WGHelpEnd : byte
{
    Moved,
    Far,
    Unable,
    Hurt,
    Disarmed,
    NoJob,
}

/// <summary>This person holds things steady for someone and can do nothing else. Moving stops it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGHelpingComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid Worker;

    /// <summary>How far the worker can go before their job begins, in tiles.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Range;

    /// <summary>Where the helper stands. Drifting off counts as moving too.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityCoordinates At;

    /// <summary>Why the hold is about to break, when it isn't the helper moving.</summary>
    [ViewVariables]
    public WGHelpEnd End;

    /// <summary>The do-after that keeps the helper in place.</summary>
    [ViewVariables]
    public ushort Holding;
}

/// <summary>Keeps the helper in place. It runs out when nobody begins a job.</summary>
[Serializable, NetSerializable]
public sealed partial class WGLendAHandDoAfterEvent : SimpleDoAfterEvent;
