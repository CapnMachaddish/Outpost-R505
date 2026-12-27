using Content.Shared.Alert;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSkrell.Circle;

/// <summary>A Skrell who can join minds. Holds everyone in the circle now.</summary>
[RegisterComponent, Access(typeof(WGSkrellCircleSystem))]
public sealed partial class WGSkrellCircleComponent : Component
{
    /// <summary>The question someone has to answer to join.</summary>
    [DataField]
    public ProtoId<AlertPrototype> AskAlert = "WGQuietCircleAsk";

    /// <summary>How long they have to answer.</summary>
    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(30);

    /// <summary>The share of their speed everyone in the circle keeps when one of them is knocked out, and for how long.</summary>
    [DataField]
    public float StaggerSpeed = 0.7f;

    [DataField]
    public TimeSpan StaggerTime = TimeSpan.FromSeconds(4);

    /// <summary>Everyone in the circle but the Skrell.</summary>
    [ViewVariables]
    public List<EntityUid> Members = new();
}

/// <summary>Someone in a circle, the Skrell at its centre included. Nobody is in two.</summary>
[RegisterComponent, Access(typeof(WGSkrellCircleSystem))]
public sealed partial class WGSkrellLinkedComponent : Component
{
    [ViewVariables]
    public EntityUid Hub;

    /// <summary>The player who agreed. If another one takes over the body, the link ends.</summary>
    [ViewVariables]
    public NetUserId? Player;

    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGQuietCircle";
}

/// <summary>Someone who can speak with their mind for now, and whether that is all their collective mind was for.</summary>
[RegisterComponent, Access(typeof(WGSkrellCircleSystem))]
public sealed partial class WGSkrellMindVoiceComponent : Component
{
    [ViewVariables]
    public bool AddedMind;
}
