using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.MedicalAlerts;

/// <summary>
/// An implant that sends its rattle again while its wearer stays critical or dead and nobody has come. Goes with
/// RattleComponent and TriggerOnMobstateChangeComponent, which send the first one.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(WGRattleRepeatSystem))]
public sealed partial class WGRattleRepeatComponent : Component
{
    /// <summary>Time between calls.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromMinutes(10);

    /// <summary>How many times the call is repeated after the first.</summary>
    [DataField]
    public int Repeats = 3;

    /// <summary>Repeats left for the wearer's present state.</summary>
    [DataField]
    public int Left;

    /// <summary>When the next one is due.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Next;
}
