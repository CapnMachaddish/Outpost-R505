using Content.Server._WG.ThrowSweep; // WOLFGATE(ThrowSweep)
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Mind.Components;
using Content.Shared.Teleportation.Systems;
using Robust.Shared.Map;

namespace Content.Server.Teleportation;

public sealed partial class PortalSystem : SharedPortalSystem
{
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private WGThrowSweepSystem _throwSweep = default!; // WOLFGATE(ThrowSweep)

    // TODO Move to shared
    protected override void LogTeleport(EntityUid portal, EntityUid subject, EntityCoordinates source,
        EntityCoordinates target)
    {
        _throwSweep.Skip(subject); // WOLFGATE(ThrowSweep): a portal jump in CollideContacts is not physics travel

        if (HasComp<MindContainerComponent>(subject) && !HasComp<GhostComponent>(subject))
            _adminLogger.Add(LogType.Teleport, LogImpact.Low, $"{ToPrettyString(subject):player} teleported via {ToPrettyString(portal)} from {source} to {target}");
    }
}
