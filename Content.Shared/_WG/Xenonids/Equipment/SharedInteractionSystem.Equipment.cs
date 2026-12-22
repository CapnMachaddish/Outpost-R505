using Content.Shared._WG.Xenonids.Equipment;

namespace Content.Shared.Interaction;

public abstract partial class SharedInteractionSystem
{
    /// <summary>Whether a user may use something by hand, or with <paramref name="operate"/> work its controls.</summary>
    public bool WgMayUse(EntityUid user, EntityUid target, bool operate = false)
    {
        var ev = new WGEquipmentUseAttemptEvent(target, operate);
        RaiseLocalEvent(user, ref ev);
        return !ev.Cancelled;
    }
}
