using System.Linq;
using Content.Server._WG.Ghost;
using Content.Server._WG.PlanetPois;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared._WG.GhostEvents;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.GhostEvents;

/// <summary>
/// Ghosts pointing the other ghosts to something. A ping is a live event like any other, so it reaches ghosts alone and
/// nobody who may not see its target.
/// </summary>
public sealed partial class WGGhostPingSystem : EntitySystem
{
    [Dependency] private GhostOrbitSystem _orbit = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGLiveEventSystem _events = default!;
    [Dependency] private WGLivePeopleSystem _people = default!;

    /// <summary>What a ghost follows that was called to a spot with nothing there.</summary>
    private static readonly EntProtoId Spot = "WGGhostPingSpot";

    /// <summary>The wait after a ping that was refused, so that asking is cheap for the server.</summary>
    private static readonly TimeSpan Refused = TimeSpan.FromSeconds(2);

    private readonly List<Ping> _pings = new();
    private readonly Dictionary<NetUserId, TimeSpan> _next = new();
    private int _nextId;

    private readonly record struct Ping(NetUserId User, string Key, EntityUid Target, EntityUid? Marker, bool AdminOnly, TimeSpan Until);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGGhostPingRequestEvent>(OnRequest);
        SubscribeLocalEvent<WGLiveEventSampleEvent>(OnSample);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _pings.Clear();
            _next.Clear();
        });
        Subs.CVar(_cfg, WGLiveEventCVars.Enabled, OnEnabled);
    }

    /// <summary>Without live events no ping is listed, so none may hold a place or a marker either.</summary>
    private void OnEnabled(bool enabled)
    {
        if (enabled)
            return;

        foreach (var ping in _pings.ToList())
        {
            End(ping);
        }
    }

    private void OnRequest(WGGhostPingRequestEvent msg, EntitySessionEventArgs args)
    {
        EntityUid? target = null;
        // A target that no longer exists is refused, and not taken for none.
        if (msg.Target is { } net)
            target = TryGetEntity(net, out var known) ? known : EntityUid.Invalid;

        var (result, wait) = TryPing(args.SenderSession, target);
        RaiseNetworkEvent(new WGGhostPingResultEvent { Result = result, Wait = (float) wait.TotalSeconds }, args.SenderSession.Channel);
    }

    /// <summary>
    /// Pings a target for a player's ghost; with none, what the ghost follows, or else the spot it floats at. Gives how
    /// long the player has to wait for the next one.
    /// </summary>
    public (WGGhostPingResult Result, TimeSpan Wait) TryPing(ICommonSession session, EntityUid? wanted)
    {
        if (session.AttachedEntity is not { Valid: true } ghost || !HasComp<GhostComponent>(ghost) || !_events.Enabled)
            return (WGGhostPingResult.NotAllowed, Refused);

        var now = _timing.CurTime;
        if (_next.TryGetValue(session.UserId, out var next) && now < next)
            return (WGGhostPingResult.TooSoon, next - now);

        if (TryComp<AdminFrozenComponent>(ghost, out var frozen) && frozen.Muted)
            return Refuse(session, WGGhostPingResult.Muted, Refused);

        Prune(now);
        var others = _pings.Where(ping => ping.User != session.UserId).ToList();
        if (others.Count >= Math.Min(_cfg.GetCVar(WGLiveEventCVars.PingMax), _events.PerKind))
            return Refuse(session, WGGhostPingResult.TooMany, others.Count > 0 ? others.Min(ping => ping.Until) - now : Refused);

        var isAdmin = _admin.IsAdmin(session);
        if (Aim(ghost, wanted, isAdmin) is not { } aim)
            return Refuse(session, WGGhostPingResult.NotAllowed, Refused);

        // One ping for each ghost: the new one takes the place of the last.
        foreach (var old in _pings.Where(ping => ping.User == session.UserId).ToList())
        {
            End(old);
        }

        var lasts = TimeSpan.FromSeconds(_cfg.GetCVar(WGLiveEventCVars.PingSeconds));
        var cooldown = TimeSpan.FromSeconds(_cfg.GetCVar(WGLiveEventCVars.PingCooldown));
        var target = aim.Target ?? SpawnAtPosition(Spot, Transform(ghost).Coordinates);
        var key = $"ping:{_nextId++}";

        // Staff ghosts are on no other ghost's list, so their ping doesn't name them either.
        var detail = isAdmin
            ? Loc.GetString("wg-live-event-ping-detail-staff", ("target", aim.Name))
            : Loc.GetString("wg-live-event-ping-detail", ("ghost", Name(ghost)), ("target", aim.Name));
        _events.Report(key, new WGLiveEvent(target, "wg-live-event-ping", detail, WGLiveEventUrgency.Notable, now, aim.AdminOnly, WGLiveEventKind.Ping,
            Author: session.Name), lasts);
        _pings.Add(new Ping(session.UserId, key, target, aim.Target == null ? target : null, aim.AdminOnly, now + lasts));
        _next[session.UserId] = now + cooldown;
        _adminLog.Add(LogType.GhostWarp, LogImpact.Low, $"{ToPrettyString(ghost):player} pinged {ToPrettyString(target):target} for the other ghosts");
        return (WGGhostPingResult.Sent, cooldown);
    }

    private (WGGhostPingResult, TimeSpan) Refuse(ICommonSession session, WGGhostPingResult result, TimeSpan wait)
    {
        // Only a short wait is held against the player: a place may come free sooner than the oldest ping runs out.
        _next[session.UserId] = _timing.CurTime + (wait < Refused ? wait : Refused);
        return (result, wait);
    }

    /// <summary>What a ping is about, its name and whether only staff may know. No target is the spot the ghost is at; null is nothing it may ping.</summary>
    private (EntityUid? Target, string Name, bool AdminOnly)? Aim(EntityUid ghost, EntityUid? wanted, bool isAdmin)
    {
        if ((wanted ?? CompOrNull<FollowerComponent>(ghost)?.Following) is { } target)
        {
            if (target == ghost || !_orbit.MayPing(ghost, target, isAdmin, out var adminOnly) || _people.Hidden(target))
                return null;

            return (target, NameOf(target), adminOnly);
        }

        var xform = Transform(ghost);
        var secret = _orbit.SecretSpot(xform.GridUid);
        if (xform.MapUid == null || secret && !isAdmin || xform.GridUid is { } hull && _people.Cloaked(hull))
            return null;

        var name = _people.PlaceOf(xform) is { } place
            ? Loc.GetString("wg-live-event-ping-spot-place", ("place", _people.PlaceName(place)))
            : Loc.GetString("wg-live-event-ping-spot");
        return (null, name, secret);
    }

    /// <summary>What the others would see it called.</summary>
    private string NameOf(EntityUid target)
    {
        if (HasComp<MapGridComponent>(target) || HasComp<WGPoiSignalComponent>(target))
            return _people.PlaceName(target);

        return HasComp<MobStateComponent>(target) ? Identity.Name(target, EntityManager) : Name(target);
    }

    /// <summary>Ends pings whose target is gone, has gone where only staff may follow or is the ghost of somebody who is staff now.</summary>
    private void OnSample(ref WGLiveEventSampleEvent args)
    {
        Prune(args.Now);
        foreach (var ping in _pings.Where(ping => !ping.AdminOnly && (StaffGhost(ping.Target) || _orbit.SecretSpot(Transform(ping.Target).GridUid))).ToList())
        {
            End(ping);
        }
    }

    private bool StaffGhost(EntityUid uid) => HasComp<GhostComponent>(uid) && _admin.IsAdmin(uid);

    private void Prune(TimeSpan now)
    {
        foreach (var ping in _pings.Where(ping => now >= ping.Until || TerminatingOrDeleted(ping.Target)).ToList())
        {
            End(ping);
        }
    }

    private void End(Ping ping)
    {
        _events.End(ping.Key);
        _pings.Remove(ping);
        if (ping.Marker is { } marker && !TerminatingOrDeleted(marker))
            QueueDel(marker);
    }
}
