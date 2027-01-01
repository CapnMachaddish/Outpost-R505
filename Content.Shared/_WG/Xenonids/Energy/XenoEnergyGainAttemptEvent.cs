namespace Content.Shared._WG.Xenonids.Energy;
public sealed class XenoEnergyGainAttemptEvent : EntityEventArgs, ICancellableEvent
{
    /// <inheritdoc/>
    public bool Cancelled { get; set; }

    /// <summary>Cancels the event.</summary>
    public void Cancel() => Cancelled = true;
}
