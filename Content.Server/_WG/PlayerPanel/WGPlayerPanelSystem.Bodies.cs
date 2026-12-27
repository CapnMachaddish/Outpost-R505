using System.Linq;
using Content.Server._WG.LogInvestigator;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.PlayerPanel;

public sealed partial class WGPlayerPanelSystem
{
    /// <summary>The player who has, or last had, each body and ghost this round.</summary>
    private readonly Dictionary<EntityUid, NetUserId> _accounts = new();

    /// <summary>The body each player had last, ghosts left out.</summary>
    private readonly Dictionary<NetUserId, EntityUid> _bodies = new();

    /// <summary>Bodies with a mind of their own that somebody else is visiting.</summary>
    private readonly HashSet<EntityUid> _visited = new();

    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        if (_visited.Remove(args.Entity))
            SendVisited();
    }

    /// <summary>Tells one staff member, or all of them, which bodies are visited.</summary>
    private void SendVisited(ICommonSession? only = null)
    {
        var ev = new WGPlayerPanelVisitedEvent(_visited.Where(uid => !TerminatingOrDeleted(uid)).Select(uid => GetNetEntity(uid)).ToList());
        if (only != null)
        {
            RaiseNetworkEvent(ev, only);
            return;
        }

        foreach (var admin in _admin.ActiveAdmins)
        {
            if (_admin.HasAdminFlag(admin, WGPlayerPanelIds.Base))
                RaiseNetworkEvent(ev, admin);
        }
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<VisitingMindComponent>(args.Entity) && TryComp(args.Entity, out MindContainerComponent? own) && own.HasMind && _visited.Add(args.Entity))
            SendVisited();

        var known = _accounts.ContainsKey(args.Entity);
        _accounts[args.Entity] = args.Player.UserId;
        if (!HasComp<GhostComponent>(args.Entity))
            _bodies[args.Player.UserId] = args.Entity;

        if (known)
            return;

        var ev = new WGPlayerPanelBodiesEvent(new List<NetEntity> { GetNetEntity(args.Entity) }, false);
        foreach (var admin in _admin.ActiveAdmins)
        {
            if (_admin.HasAdminFlag(admin, WGPlayerPanelIds.Base))
                RaiseNetworkEvent(ev, admin);
        }
    }

    /// <summary>Tells a staff member which bodies are players', or that they no longer need to know.</summary>
    private void SendBodies(ICommonSession admin)
    {
        var bodies = new List<NetEntity>();
        if (_admin.HasAdminFlag(admin, WGPlayerPanelIds.Base))
        {
            foreach (var gone in _accounts.Keys.Where(uid => TerminatingOrDeleted(uid)).ToList())
            {
                _accounts.Remove(gone);
            }

            bodies.AddRange(_accounts.Keys.Select(uid => GetNetEntity(uid)));
            SendVisited(admin);
        }

        RaiseNetworkEvent(new WGPlayerPanelBodiesEvent(bodies, true), admin);
    }

    /// <summary>The player a body or ghost belongs to, or belonged to last.</summary>
    public bool TryGetAccount(EntityUid uid, out NetUserId user)
    {
        if (LogInvestigatorEui.PlayerOf(EntityManager, uid) is { } owner)
        {
            user = new NetUserId(owner);
            return true;
        }

        return _accounts.TryGetValue(uid, out user);
    }

    private EntityUid? FindBody(NetUserId user, ICommonSession? session, MindComponent? mind)
    {
        // What the mind owns comes first: an admin's ghost or somebody they control is only visited.
        if (mind?.OwnedEntity is { } owned && IsBody(owned))
            return owned;

        if (session?.AttachedEntity is { } attached && IsBody(attached))
            return attached;

        if (_bodies.TryGetValue(user, out var last) && IsBody(last) && StillTheirs(last, user))
            return last;

        return mind?.LastMob is { } mob && IsBody(mob) && StillTheirs(mob, user) ? mob : null;
    }

    private bool IsBody(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && !HasComp<GhostComponent>(uid);
    }

    private bool StillTheirs(EntityUid uid, NetUserId user)
    {
        return !TryGetAccount(uid, out var owner) || owner == user;
    }
}
