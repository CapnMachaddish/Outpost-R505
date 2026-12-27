using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceIpc;

/// <summary>
/// A machine person that can read one of its gauges out loud. Its owner picks the gauge and never the words. A body of flesh
/// has only the instruments that look outwards. The client has it too, as that opens the wheel.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGMachineReadingComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionMachineReading";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>How long the machine stands still to take the reading.</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    /// <summary>The wait after one reading before the next.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(15);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");

    /// <summary>When the next reading can start. Server only.</summary>
    [ViewVariables]
    public TimeSpan NextReading;
}

/// <summary>What a machine can read out.</summary>
[Serializable, NetSerializable]
public enum WGReadingGauge : byte
{
    Air,
    Radiation,

    /// <summary>For a chassis only, as is the next.</summary>
    Charge,
    Fault,
}

/// <summary>Opens the wheel of gauges on the owner's client.</summary>
public sealed partial class WGMachineReadingActionEvent : InstantActionEvent;

/// <summary>Client to server: read this gauge out.</summary>
[Serializable, NetSerializable]
public sealed class WGPickGaugeMessage : EntityEventArgs
{
    public WGReadingGauge Gauge;
}

/// <summary>Raised on a machine once it has stood still long enough for its reading.</summary>
[Serializable, NetSerializable]
public sealed partial class WGMachineReadingDoAfterEvent : SimpleDoAfterEvent
{
    public readonly WGReadingGauge Gauge;

    public WGMachineReadingDoAfterEvent(WGReadingGauge gauge)
    {
        Gauge = gauge;
    }
}
