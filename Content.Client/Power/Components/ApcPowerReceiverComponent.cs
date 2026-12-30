using Content.Shared.Power.Components;

namespace Content.Client.Power.Components;

[RegisterComponent]
public sealed partial class ApcPowerReceiverComponent : SharedApcPowerReceiverComponent
{
    public override float Load { get; set; }

    // WOLFGATE(Power) START: read from the prototype like the server, which never sends values that match it
    /// <inheritdoc/>
    [DataField]
    public override bool NeedsPower { get; set; } = true;

    /// <inheritdoc/>
    [DataField]
    public override bool PowerDisabled { get; set; }
    // WOLFGATE END
}
