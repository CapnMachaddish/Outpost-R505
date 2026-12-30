using Content.Shared.Alert;
using Content.Shared.FixedPoint;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceChitinid.TakeTheGlow;

/// <summary>A body that can draw another's radiation damage into itself. It needs <c>Chitinid</c> to pack it into a stone.</summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(WGTakeGlowSystem))]
public sealed partial class WGTakeGlowComponent : Component
{
    /// <summary>The most radiation damage one hold moves.</summary>
    [DataField]
    public FixedPoint2 Amount = 15;

    /// <summary>The most it takes from others in one <see cref="Window"/>, whoever they are.</summary>
    [DataField]
    public FixedPoint2 Cap = 30;

    [DataField]
    public TimeSpan Window = TimeSpan.FromMinutes(5);

    [DataField]
    public TimeSpan HoldTime = TimeSpan.FromSeconds(10);

    /// <summary>The question a patient who is awake answers first.</summary>
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGTakeGlowOffer";

    [DataField]
    public TimeSpan AskTime = TimeSpan.FromSeconds(20);

    /// <summary>Taken from others since the window opened.</summary>
    [DataField]
    public FixedPoint2 Taken;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan WindowEnds;

    /// <summary>The player who agreed to the hold under way, or null if the patient was out cold when it began.</summary>
    [ViewVariables]
    public NetUserId? AgreedBy;
}
