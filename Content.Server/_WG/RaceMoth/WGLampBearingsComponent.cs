using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceMoth;

/// <summary>A body that can feel where lamps and fires burn around it.</summary>
[RegisterComponent, Access(typeof(WGLampBearingsSystem))]
public sealed partial class WGLampBearingsComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionLampBearings";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>How long the body keeps still first.</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    /// <summary>The wait after it felt for light. Being disturbed first starts none.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromSeconds(60);

    /// <summary>How long the glows last.</summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(10);

    /// <summary>How far it feels, in tiles.</summary>
    [DataField]
    public float Reach = 30f;

    /// <summary>How near a light has to be for its spot to show. One farther off shows only its direction.</summary>
    [DataField]
    public float NearReach = 12f;

    /// <summary>The most spots shown, nearest first.</summary>
    [DataField]
    public int MaxNear = 60;

    /// <summary>Multiplier on how long a flash blinds the eyes while the glows last.</summary>
    [DataField]
    public float FlashMultiplier = 2f;

    [ViewVariables]
    public TimeSpan NextUse;

    [ViewVariables]
    public TimeSpan LookingUntil;
}
