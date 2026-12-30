using Content.Shared.Rejuvenate;

namespace Content.Server.Administration.Systems;

public sealed class RejuvenateSystem : EntitySystem
{
    // WOLFGATE(Wolfmed) START: a heal in the game clears less than one by staff
    // public void PerformRejuvenate(EntityUid target)
    public void PerformRejuvenate(EntityUid target, bool staff = true)
    {
        RaiseLocalEvent(target, new RejuvenateEvent { WGStaff = staff });
        // WOLFGATE END
    }
}
