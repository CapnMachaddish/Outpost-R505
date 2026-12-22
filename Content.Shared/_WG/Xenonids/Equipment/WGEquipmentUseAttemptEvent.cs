namespace Content.Shared._WG.Xenonids.Equipment;

/// <summary>
/// Raised on a user about to use something by hand, by verb or through its window. Not for attacks, abilities, pulling or
/// climbing, which <c>InteractionAttemptEvent</c> covers: a xenonid that can't work a machine can still melt it.
/// </summary>
/// <param name="Target">What is used.</param>
/// <param name="Operate">Whether this works its controls, such as a window, a cyborg's panel or a synthetic's chassis bay.</param>
/// <param name="Cancelled">Whether the user is refused.</param>
[ByRefEvent]
public record struct WGEquipmentUseAttemptEvent(EntityUid Target, bool Operate, bool Cancelled = false);
