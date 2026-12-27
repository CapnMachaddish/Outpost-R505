using System.Numerics;
using Content.Server._WG.Ordnance;
using Content.Server._WG.Planets;
using Content.Server._WG.Remade.Monolith;
using Content.Server.Administration.Systems;
using Content.Server.GameTicking;
using Content.Server.Nuke;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Ghost;
using Content.Shared._WG.Planets;
using Content.Shared._WG.Remade;
using Content.Shared._WG.Warheads;
using Content.Shared._WG.Xenonids;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Nuke;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Ghost;

// The faction and place each target is listed under, its account, and which events are live.
public sealed partial class GhostOrbitSystem
{
    [Dependency] private AdminSystem _accountInfo = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private GhostNoticeSystem _notices = default!;

    /// <summary>How old the caches below may be when one target is built on its own.</summary>
    private static readonly TimeSpan GroupingAge = TimeSpan.FromSeconds(10);

    private const int PlaceSector = 0;
    private const int PlaceWorld = 1;
    private const int PlaceTransit = 2;
    private const int PlaceOther = 3;

    /// <summary>Each map's place for the request being built, so every target on a map shares one lookup.</summary>
    private readonly Dictionary<EntityUid, (string Name, int Order)> _places = new();

    /// <summary>Each world's orbit map, so an orbiting target is listed under its world.</summary>
    private readonly Dictionary<EntityUid, string> _orbitWorlds = new();

    /// <summary>The listed target of each account, for an admin's owner links.</summary>
    private readonly Dictionary<NetUserId, GhostOrbitTarget> _accounts = new();

    private TimeSpan? _groupedAt;

    /// <summary>Clears the per-build caches and notes every world's orbit map and which hulls only admins may warp to.</summary>
    private void BeginGrouping()
    {
        _groupedAt = _timing.CurTime;
        _places.Clear();
        _orbitWorlds.Clear();
        _accounts.Clear();
        BeginPlaces();
        var bodies = AllEntityQuery<WGSectorPlanetComponent, MetaDataComponent>();
        while (bodies.MoveNext(out _, out var body, out var meta))
        {
            if (TryGetEntity(body.OrbitMap, out var orbit))
                _orbitWorlds[orbit.Value] = meta.EntityName;
        }
    }

    /// <summary>Fills in a target's faction from the company of the entity or grid that carries one.</summary>
    private void SetFaction(ref GhostOrbitTarget target, EntityUid? holder)
    {
        if (TryComp<CompanyComponent>(holder, out var company))
            SetCompany(ref target, company.CompanyName);
    }

    /// <summary>Fills in the faction a company belongs to: its name, tag and colour.</summary>
    private void SetCompany(ref GhostOrbitTarget target, string? company)
    {
        if (GhostOrbitFactions.Of(_proto, Loc, company) is { } faction)
            (target.Faction, target.FactionTag, target.FactionColor) = (faction.Name, faction.Tag, faction.Color);
    }

    /// <summary>Fills in where a target is: the sector, a world (surface, caves or orbit), or in transit.</summary>
    private void SetPlace(ref GhostOrbitTarget target, TransformComponent xform)
    {
        if (xform.MapUid is not { } map)
            return;

        if (!_places.TryGetValue(map, out var place))
        {
            place = PlaceOf(map);
            _places[map] = place;
        }

        target.Place = place.Name;
        target.PlaceOrder = place.Order;
        target.Map = xform.MapID;
        target.Position = Rounded(_transform.GetWorldPosition(xform));
    }

    private (string Name, int Order) PlaceOf(EntityUid map)
    {
        if (TryComp<WGPlanetLayerComponent>(map, out var layer) && TryGetEntity(layer.Network, out var network)
            && TryComp<WGPlanetNetworkComponent>(network, out var networkComp) && networkComp.Planet is { } body
            && !TerminatingOrDeleted(body))
            return (Name(body), PlaceWorld);

        if (_orbitWorlds.TryGetValue(map, out var world))
            return (world, PlaceWorld);

        if (HasComp<FTLMapComponent>(map) || HasComp<CEZTransitMapComponent>(map))
            return (Loc.GetString("wg-ghost-orbit-place-transit"), PlaceTransit);

        if (Transform(map).MapID == _ticker.DefaultMap)
            return (Loc.GetString("wg-ghost-orbit-place-sector"), PlaceSector);

        return (Name(map), PlaceOther);
    }

    /// <summary>
    /// Whether something is happening with a point of interest, or it is only there: a nuke or a warhead only while armed, a
    /// drop beacon once planted, a Scion once it sings. A singularity, a tesla ball, a rift or a flesh ship always is.
    /// </summary>
    private bool InterestActive(EntityUid uid)
    {
        if (TryComp<NukeComponent>(uid, out var nuke))
            return nuke.Status == NukeStatus.ARMED;

        if (TryComp<WGOrdnanceBeaconComponent>(uid, out var beacon))
            return beacon.LandsAt != null;

        if (TryComp<WGWarheadComponent>(uid, out var warhead))
            return warhead.State != WGWarheadState.Safe;

        return !TryComp<WGMonolithComponent>(uid, out var scion) || scion.Stage != WGMonolithStage.Quiet;
    }

    /// <summary>Renews the caches for a target built on its own, unless a list was built just now.</summary>
    private void RefreshGrouping()
    {
        if (_groupedAt is not { } at || _timing.CurTime < at || _timing.CurTime - at > GroupingAge)
            BeginGrouping();
    }

    private static Vector2 Rounded(Vector2 position) => new(MathF.Round(position.X), MathF.Round(position.Y));

    /// <summary>Fills in what only admins get: whose account plays the target, their playtime and whether they are an antagonist.</summary>
    private void SetAccount(ref GhostOrbitTarget target, NetUserId? user, EntityUid? mindId)
    {
        if (user is not { } id)
            return;

        var info = _accountInfo.GetCachedPlayerInfo(id);
        target.Username = info?.Username ?? (_player.TryGetPlayerData(id, out var data) ? data.UserName : null);
        target.Playtime = info?.OverallPlaytime;
        target.Balance = mindId != null ? KnownBalance(info?.Balance) : null;
        target.Antagonist = mindId != null && _roles.MindIsAntagonist(mindId);
    }

    /// <summary>A balance as the admins' player list gives it, or null for its mark of one it couldn't find out.</summary>
    public static int? KnownBalance(int? listed) => listed == int.MinValue ? null : listed;

    /// <summary>Remembers which target an account plays, a living body before a dead one.</summary>
    private void NoteAccount(NetUserId user, GhostOrbitTarget target)
    {
        if (!_accounts.TryGetValue(user, out var known) || known.Category == GhostOrbitCategory.Dead && IsLivingPlayer(target.Category))
            _accounts[user] = target;
    }

    /// <summary>
    /// Points each ship at its owner. An admin's list goes by the owner's account. Everybody else's goes by the name on the
    /// deed, and only when exactly one listed character has it: the account would show that two characters are one player.
    /// </summary>
    private void LinkOwners(List<GhostOrbitTarget> targets, bool isAdmin)
    {
        var byName = new Dictionary<string, NetEntity>();
        foreach (var target in targets)
        {
            if (!IsLivingPlayer(target.Category) && target.Category != GhostOrbitCategory.Dead)
                continue;

            if (!byName.TryAdd(target.Name, target.Entity))
                byName[target.Name] = NetEntity.Invalid;
        }

        for (var i = 0; i < targets.Count; i++)
        {
            var ship = targets[i];
            if (ship.Category != GhostOrbitCategory.Ship)
                continue;

            // With the account known, somebody else of the same name is not the owner.
            if (isAdmin && TryGetEntity(ship.Entity, out var grid) && TryComp<ShipOwnershipComponent>(grid, out var ownership))
                ship.Owner = _accounts.TryGetValue(ownership.OwnerUserId, out var player) ? player.Entity : NetEntity.Invalid;
            else if (ship.OwnerName is { } name && byName.TryGetValue(name, out var named))
                ship.Owner = named;

            targets[i] = ship;
        }
    }

    /// <summary>
    /// Points one ship at its owner by the rules of <see cref="LinkOwners"/>, which need every player: a name two of them
    /// share links to neither.
    /// </summary>
    private GhostOrbitTarget LinkOwner(GhostOrbitTarget ship, bool isAdmin)
    {
        _accounts.Clear();
        var targets = new List<GhostOrbitTarget>();
        var seen = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<MindContainerComponent, MobStateComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var container, out var mobState, out var xform, out var meta))
        {
            if (container.Mind == null && !HasComp<ActorComponent>(uid) || _ghostQuery.HasComp(uid) || !Listable(uid, xform, meta))
                continue;

            var mind = CompOrNull<MindComponent>(container.Mind);
            if (MobCategory(uid, mobState, mind, CompOrNull<XenoComponent>(uid)) is not { } category || category == GhostOrbitCategory.Npc)
                continue;

            seen.Add(uid);
            var target = new GhostOrbitTarget { Entity = GetNetEntity(uid), Name = meta.EntityName, Category = category };
            if (isAdmin && mind?.UserId is { } user)
                NoteAccount(user, target);
            targets.Add(target);
        }

        AddSessions(targets, seen, isAdmin);
        targets.Add(ship);
        LinkOwners(targets, isAdmin);
        return targets[^1];
    }

    private static bool IsLivingPlayer(GhostOrbitCategory category)
    {
        return category is GhostOrbitCategory.Alive or GhostOrbitCategory.Critical or GhostOrbitCategory.Xenonid
            or GhostOrbitCategory.Disconnected;
    }
}
