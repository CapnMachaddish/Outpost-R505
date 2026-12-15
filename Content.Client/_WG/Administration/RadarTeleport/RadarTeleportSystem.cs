using Content.Client.Administration.Managers;
using Content.Shared._WG.Administration.RadarTeleport;
using Content.Shared.Administration;
using Content.Shared.Ghost;
using Robust.Client.Player;
using Robust.Shared.Map;

namespace Content.Client._WG.Administration.RadarTeleport;

/// <summary>
/// Lets a ghost teleport to a spot clicked on the mass scanner: an admin from the admin scanner while its toggle is
/// on, any other ghost from the plain scanner, within its range (#1518).
/// </summary>
public sealed partial class RadarTeleportSystem : EntitySystem
{
    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>
    /// Whether a click on the admin scanner teleports. Kept here so it survives the window closing.
    /// </summary>
    public bool Enabled;

    /// <summary>
    /// True while the local player is an admin in a ghost, who gets the admin scanner.
    /// </summary>
    public bool CanTeleport()
    {
        return _admin.HasFlag(AdminFlags.Admin) && IsGhost();
    }

    /// <summary>True while the local player is a ghost.</summary>
    public bool IsGhost()
    {
        return HasComp<GhostComponent>(_player.LocalEntity);
    }

    /// <summary>
    /// Asks the server to move the local ghost to the clicked admin scanner coordinates.
    /// </summary>
    public void RequestTeleport(EntityUid? console, EntityCoordinates coordinates)
    {
        if (!Enabled || !CanTeleport())
            return;

        Send(console, coordinates);
    }

    /// <summary>Asks the server to move the local ghost to a spot clicked on the plain scanner of the console.</summary>
    public void RequestGhostTeleport(EntityUid? console, EntityCoordinates coordinates)
    {
        if (IsGhost())
            Send(console, coordinates);
    }

    private void Send(EntityUid? console, EntityCoordinates coordinates)
    {
        if (!coordinates.IsValid(EntityManager))
            return;

        var target = _transform.ToMapCoordinates(coordinates);
        if (target.MapId == MapId.Nullspace)
            return;

        RaiseNetworkEvent(new RadarTeleportRequestEvent(GetNetEntity(console) ?? NetEntity.Invalid, target));
    }
}
