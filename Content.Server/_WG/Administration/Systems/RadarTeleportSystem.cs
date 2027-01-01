using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared._WG.Administration.RadarTeleport;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.Ghost;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Administration.Systems;

/// <summary>
/// Moves a ghost to the spot it clicked on the mass scanner.
/// </summary>
public sealed partial class RadarTeleportSystem : EntitySystem
{
    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private FollowerSystem _follower = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    /// <summary>How long a ghost who isn't an admin waits between teleports.</summary>
    public static readonly TimeSpan GhostCooldown = TimeSpan.FromSeconds(1);

    /// <summary>When each non-admin player may next teleport.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _nextTeleport = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RadarTeleportRequestEvent>(OnTeleportRequest);
        _playerManager.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _playerManager.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _nextTeleport.Remove(args.Session.UserId);
    }

    private void OnTeleportRequest(RadarTeleportRequestEvent ev, EntitySessionEventArgs args)
    {
        TryTeleport(args.SenderSession, GetEntity(ev.Console), ev.Target);
    }

    /// <summary>
    /// Moves the player's ghost to the target. An admin may go to any map. Any other ghost needs the console's scanner
    /// open, a target within its range on its map, and a second since its last teleport (#1518).
    /// </summary>
    public bool TryTeleport(ICommonSession player, EntityUid console, MapCoordinates target)
    {
        if (player.AttachedEntity is not { } ghost
            || !HasComp<GhostComponent>(ghost)
            || !float.IsFinite(target.X)
            || !float.IsFinite(target.Y)
            || !_map.MapExists(target.MapId))
            return false;

        var admin = _adminManager.HasAdminFlag(player, AdminFlags.Admin);
        var now = _timing.CurTime;
        if (!admin)
        {
            if (!CanGhostTeleport(ghost, console, target)
                || (_nextTeleport.TryGetValue(player.UserId, out var next) && now < next))
                return false;

            _nextTeleport[player.UserId] = now + GhostCooldown;
        }

        if (TryComp<FollowerComponent>(ghost, out var follower))
            _follower.StopFollowingEntity(ghost, follower.Following);

        var xform = Transform(ghost);
        _transform.SetMapCoordinates((ghost, xform), target);
        _transform.AttachToGridOrMap(ghost, xform);
        if (TryComp<PhysicsComponent>(ghost, out var physics))
            _physics.SetLinearVelocity(ghost, Vector2.Zero, body: physics);

        if (admin)
        {
            _adminLogger.Add(LogType.Teleport, LogImpact.Low,
                $"{ToPrettyString(ghost):player} teleported to {target} from the mass scanner");
        }

        return true;
    }

    /// <summary>
    /// Whether the ghost has the console's scanner open and the target is on the console's map within its range.
    /// </summary>
    private bool CanGhostTeleport(EntityUid ghost, EntityUid console, MapCoordinates target)
    {
        if (!TryComp<RadarConsoleComponent>(console, out var radar)
            || !_ui.IsUiOpen(console, RadarConsoleUiKey.Key, ghost))
            return false;

        var origin = _transform.GetMapCoordinates(console);
        return origin.MapId == target.MapId
            && Vector2.DistanceSquared(origin.Position, target.Position) <= radar.MaxRange * radar.MaxRange;
    }
}
