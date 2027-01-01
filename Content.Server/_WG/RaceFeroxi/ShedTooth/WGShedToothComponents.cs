using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceFeroxi.ShedTooth;

/// <summary>A mouth whose teeth come loose and grow back.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGShedToothComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionShedTooth";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId Tooth = "WGFeroxiTooth";

    /// <summary>How long it takes to work a tooth out.</summary>
    [DataField]
    public TimeSpan WorkTime = TimeSpan.FromSeconds(5);

    /// <summary>The least time between two teeth.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromMinutes(20);

    /// <summary>How long the bite is weaker after that.</summary>
    [DataField]
    public TimeSpan SoreTime = TimeSpan.FromMinutes(10);

    /// <summary>The share of its damage a sore bite does: 4 for a Feroxi's 7.</summary>
    [DataField]
    public float SoreShare = 4f / 7f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReadyAt;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan SoreUntil;
}

/// <summary>A shed tooth, loose or on a cord. It names nobody unless the one it came from scratches their name in.</summary>
[RegisterComponent]
public sealed partial class WGFeroxiToothComponent : Component
{
    /// <summary>The name scratched into it.</summary>
    [DataField]
    public string? Giver;

    /// <summary>Whose mouth it came from, and who played them then. Only they can put their name on it. It isn't saved.</summary>
    [ViewVariables]
    public EntityUid? Donor;

    [ViewVariables]
    public NetUserId? DonorUser;

    /// <summary>What it becomes on a cord. Null for one that hangs on a cord already.</summary>
    [DataField]
    public EntProtoId? Necklace;

    [DataField]
    public TimeSpan StringTime = TimeSpan.FromSeconds(3);
}
