using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Storage.Components;

namespace Content.Server.Explosion.EntitySystems;

/// <summary>
/// The blast of an NPC crew's round or mine spares whomever the round itself would. A blast deals its damage with no
/// origin, and long after the round is gone, so the crewman who fired it is kept with the queued explosion.
/// </summary>
public sealed partial class ExplosionSystem
{
    [Dependency] private WGCrewFriendlyFireSystem _wgCrewFire = default!;

    /// <summary>The crewman whose blast is hitting the tile being processed; null when it is nobody's.</summary>
    private EntityUid? _wgBlastCrew;

    /// <summary>Whether the blast being processed spares a hull or an entity.</summary>
    private bool WgSparedByCrew(EntityUid target)
    {
        return _wgBlastCrew is { } crewman && _wgCrewFire.SparedByBlast(crewman, target);
    }

    /// <summary>Whether the blast passes over an entity and all it holds. A spared locker still lets it reach whoever is inside.</summary>
    private bool WgPassedOver(EntityUid target)
    {
        return WgSparedByCrew(target) && !HasComp<EntityStorageComponent>(target);
    }
}
