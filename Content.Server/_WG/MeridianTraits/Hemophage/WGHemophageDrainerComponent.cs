using Robust.Shared.Prototypes;

namespace Content.Server._WG.MeridianTraits.Hemophage;

/// <summary>A body with a corrupted tongue in it, which gives it Drain Victim and Ask to Feed.</summary>
[RegisterComponent]
public sealed partial class WGHemophageDrainerComponent : Component
{
    [DataField]
    public EntProtoId DrainActionId = "WGActionHemophageDrain";

    [DataField]
    public EntityUid? DrainAction;

    [DataField]
    public EntProtoId AskActionId = "WGActionHemophageAskFeed";

    [DataField]
    public EntityUid? AskAction;

    /// <summary>How long the person asked has to answer before the ask lapses.</summary>
    [DataField]
    public TimeSpan AskTimeout = TimeSpan.FromSeconds(20);

    /// <summary>How long before the same person can be asked again, whatever their answer.</summary>
    [DataField]
    public TimeSpan AskCooldown = TimeSpan.FromSeconds(90);

    /// <summary>
    /// When a person who can't answer is reported as declining, picked at random in this range so it reads like a
    /// player's answer.
    /// </summary>
    [DataField]
    public TimeSpan AskSilentMin = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan AskSilentMax = TimeSpan.FromSeconds(20);

    /// <summary>When each person asked can next be asked.</summary>
    public Dictionary<EntityUid, TimeSpan> NextAsk = new();
}
