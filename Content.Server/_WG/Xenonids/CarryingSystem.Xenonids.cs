using Content.Shared._WG.RMCCore.Pulling;

namespace Content.Server.Carrying;

public sealed partial class CarryingSystem
{
    [Dependency] private RMCPullingSystem _wgPulling = default!;

    /// <summary>Xenonids can't drag most dead bodies, and carrying one got around that.</summary>
    private bool WgCantTakeDead(EntityUid carrier, EntityUid carried)
    {
        return _wgPulling.IsDeadBlocked(carrier, carried);
    }
}
