using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RMCCore.Vents;

[Serializable, NetSerializable]
public sealed partial class VentEnterDoafterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class VentExitDoafterEvent : SimpleDoAfterEvent;

public sealed partial class VentEnterAttemptEvent : EntityEventArgs, ICancellableEvent
{
    /// <inheritdoc/>
    public bool Cancelled { get; set; }

    /// <summary>Cancels the event.</summary>
    public void Cancel() => Cancelled = true;
}
