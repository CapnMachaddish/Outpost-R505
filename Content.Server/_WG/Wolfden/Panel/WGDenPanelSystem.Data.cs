using System.Linq;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.Shapes;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server._WG.Wolfden.Events;
using Content.Server._WG.Wolfden.Homes;
using Content.Shared._WG.Shards;
using Content.Shared._WG.WolfWeather;
using Content.Shared._WG.Wolfden;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared._WG.Wolfden.Panel;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Wolfden.Panel;

/// <summary>What the panels show.</summary>
public sealed partial class WGDenPanelSystem
{
    /// <summary>Most people of a zone that are named. The rest is counted.</summary>
    private const int MostOccupants = 40;

    // All panels are sent the same lists, so they are built once each time.
    private List<WGDenZoneRow>? _zoneRows;
    private List<WGDenPersonRow>? _personRows;

    private void ForgetRows()
    {
        _zoneRows = null;
        _personRows = null;
    }

    /// <summary>What there is to pick from. Prototypes, so it stays the same.</summary>
    public WGDenPanelSetupMessage Setup(ICommonSession viewer)
    {
        var events = _proto.EnumeratePrototypes<WGDenEventPrototype>().OrderBy(one => one.Tone).ThenBy(one => one.ID, StringComparer.Ordinal);
        return new WGDenPanelSetupMessage
        {
            Enabled = Enabled,
            Flags = Flags(viewer),
            Forms = _den.Buildable().Select(form => new WGDenChoice(form.ID, Loc.GetString(form.Name))).ToList(),
            Folks = Enum.GetValues<WGHubFolk>().Select(folk => new WGDenChoice($"{folk}", _den.FolkName(folk))).ToList(),
            Events = events.Select(one => new WGDenChoice(one.ID, Loc.GetString("wg-den-panel-event-choice",
                ("event", Loc.GetString(one.Name)), ("tone", Loc.GetString($"wg-den-board-tone-{one.Tone.ToString().ToLowerInvariant()}"))))).ToList(),
            Weathers = _proto.EnumeratePrototypes<WolfWeatherPrototype>().Select(one => one.ID).Order(StringComparer.Ordinal).Select(id => new WGDenChoice(id, id)).ToList(),
        };
    }

    public List<WGDenZoneRow> ZoneRows()
    {
        if (_zoneRows != null)
            return _zoneRows;

        var people = _shards.CountPeople();
        var players = PlayersByMap();
        return _zoneRows = _shards.Shards.Select(shard =>
        {
            _homes.TryGetHome(shard, out var home);
            return new WGDenZoneRow(shard.Id, KindOf(shard), StateOf(shard), _homes.NameOf(shard), home == null ? "" : _homes.OwnerOf(home), home?.Shared ?? false,
                shard.Map is { } map ? players.GetValueOrDefault(map) : 0, people.GetValueOrDefault(shard), shard.Fault != null, home?.Visited);
        }).ToList();
    }

    private Dictionary<EntityUid, int> PlayersByMap()
    {
        var players = new Dictionary<EntityUid, int>();
        foreach (var player in _players.Sessions)
        {
            if (player.AttachedEntity is { } body && !HasComp<GhostComponent>(body) && Transform(body).MapUid is { } map)
                players[map] = players.GetValueOrDefault(map) + 1;
        }

        return players;
    }

    private WGDenZoneKind KindOf(WGShard shard)
    {
        if (shard == _den.HubZone)
            return WGDenZoneKind.Hub;
        if (shard.Kind == WGDenSystem.HubKind)
            return WGDenZoneKind.OtherHub;

        return shard.Kind == WGDenHomeSystem.HomeKind ? WGDenZoneKind.Home : WGDenZoneKind.Wild;
    }

    public static WGDenZoneState StateOf(WGShard shard)
    {
        if (shard.Goal == WGShardGoal.Gone)
            return WGDenZoneState.GoingAway;

        return shard.State switch
        {
            WGShardState.Stored => WGDenZoneState.Asleep,
            WGShardState.Queued => WGDenZoneState.Queued,
            WGShardState.Building => WGDenZoneState.Building,
            WGShardState.Awake => WGDenZoneState.Awake,
            WGShardState.Blinking => WGDenZoneState.Saving,
            WGShardState.Leaving => WGDenZoneState.GoingToSleep,
            _ => WGDenZoneState.GoingAway,
        };
    }

    /// <summary>A zone in full, or null if there is none with that ID any more.</summary>
    public WGDenZoneDetail? Zone(Guid id)
    {
        if (!_shards.TryGetShard(id, out var shard))
            return null;

        var occupants = shard.Map is { } map && !TerminatingOrDeleted(map) ? _shards.BodiesIn(map).ToList() : new List<EntityUid>();
        var half = CompOrNull<WGGatesComponent>(shard.Map) is { Half: > 0 } gates ? gates.Half : _shards.HalfSize(shard);
        var hub = shard == _den.HubZone;
        return new WGDenZoneDetail
        {
            Id = shard.Id,
            Kind = KindOf(shard),
            State = StateOf(shard),
            Name = _homes.NameOf(shard),
            KindName = _homes.KindOf(shard),
            Kept = _shards.Keeps(shard) == WGShardKeep.Everything,
            Seed = shard.Seed,
            Size = half * 2,
            Things = shard.Things,
            Fault = shard.Fault ?? "",
            SavedAt = shard.File is { } file ? WGShardStore.WrittenAt(file) : null,
            File = shard.File ?? "",
            Players = shard.Map is { } here ? PlayersByMap().GetValueOrDefault(here) : 0,
            People = _shards.CountPeople(shard),
            Occupants = occupants.Select(Occupant).OrderByDescending(one => one.Online).ThenBy(one => one.Name, StringComparer.OrdinalIgnoreCase).ThenBy(one => one.Body.Id).Take(MostOccupants).ToList(),
            Costs = shard.Work.OrderBy(work => work.Key)
                .Select(work => new WGDenZoneCost((byte) work.Key, (int) work.Value.Ms, work.Value.Ticks, MathF.Round((float) work.Value.Longest, 1), (int) (work.Value.Bytes / (1024 * 1024)))).ToList(),
            Home = _homes.TryGetHome(shard, out var home) ? Home(home) : null,
            Hub = hub ? Hub() : null,
            NextEvent = _events.NextIn(shard) is { } next ? Minutes(next) : null,
            Fitting = _shards.IsOpen(shard) ? _events.Fitting(shard).ConvertAll(one => Loc.GetString(one.Name)) : new List<string>(),
            Planned = _events.Planned.Where(one => one.InHub ? hub : one.Shard == null || one.Shard == shard).Select(Planned).ToList(),
        };
    }

    private WGDenOccupant Occupant(EntityUid uid)
    {
        var user = CompOrNull<MindComponent>(CompOrNull<MindContainerComponent>(uid)?.Mind)?.UserId ?? CompOrNull<ActorComponent>(uid)?.PlayerSession.UserId;
        if (user == null && CompOrNull<WGShardSleeperComponent>(uid)?.User is { } sleeper && sleeper != Guid.Empty)
            user = new NetUserId(sleeper);

        var known = user is { } who && _players.TryGetPlayerData(who, out var data) ? data.UserName : "";
        return new WGDenOccupant(GetNetEntity(uid), Name(uid), known, user is { } on && _players.TryGetSessionById(on, out _));
    }

    public WGDenHomeDetail Home(WGDenHome home)
    {
        return new WGDenHomeDetail
        {
            Owner = home.Owner,
            OwnerName = _homes.OwnerOf(home),
            Shared = home.Shared,
            Name = home.Name,
            Door = home.Door,
            Code = home.Code,
            Members = home.Members.Select(one => new WGDenPerson(one.Key, one.Value.Name, one.Value.Rank)).OrderBy(one => one.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            Asked = People(home.Asked),
            Invited = People(home.Invited),
            Shape = _proto.TryIndex<WGLandShapePrototype>(home.Shape, out var shape) ? Loc.GetString(shape.Name) : home.Shape,
            Resets = home.Resets,
            Visited = home.Visited,
            Due = home.Due == DateTime.MaxValue || !_homes.LandRenews ? null : home.Due,
            CanRenew = _homes.LandRenews,
        };

        static List<WGDenPerson> People(Dictionary<Guid, string> all)
        {
            return all.Select(one => new WGDenPerson(one.Key, one.Value, WGDenRank.Member)).OrderBy(one => one.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
    }

    private WGDenHubDetail Hub()
    {
        var detail = new WGDenHubDetail
        {
            Next = _den.Building is { } next ? _den.HubName(next) : "",
            Mood = _den.Mood,
            Wear = (int) _den.StoneWear,
            Causes = _den.Causes.OrderBy(cause => cause.Name, StringComparer.Ordinal)
                .Select(cause => new WGDenCauseRow(cause.Name, cause.Strength, cause.Until is { } until ? Minutes(until) : null)).ToList(),
        };
        if (_den.Hub is not { } hub)
            return detail;

        detail.Form = Loc.GetString(_proto.Index(hub.Form).Name);
        detail.Folk = _den.FolkName(hub.Folk);
        detail.Number = hub.Number;
        detail.Season = hub.Season;
        return detail;
    }

    private WGDenPlannedRow Planned(WGDenPlannedEvent one) => new(one.Id, Loc.GetString(one.Event.Name), _homes.PlaceOf(one), Minutes(one.At), one.Missed);

    /// <summary>Whole minutes until then, so that nothing is sent for less.</summary>
    private int Minutes(TimeSpan at) => (int) Math.Ceiling(Math.Max(0, (at - _timing.CurTime).TotalMinutes));

    public List<WGDenPersonRow> PersonRows()
    {
        if (_personRows != null)
            return _personRows;

        // Every home is looked at once, and not once for each player.
        var own = new Dictionary<Guid, (WGShard Shard, DateTime Visited)>();
        var shared = new Dictionary<Guid, WGShard>();
        foreach (var (shard, home) in _homes.All())
        {
            if (home.Shared)
            {
                shared.TryAdd(home.Owner, shard);
                foreach (var member in home.Members.Keys)
                {
                    shared.TryAdd(member, shard);
                }
            }
            else if (!own.TryGetValue(home.Owner, out var other) || home.Visited > other.Visited)
                own[home.Owner] = (shard, home.Visited);
        }

        return _personRows = _players.Sessions.Select(player =>
        {
            var body = player.AttachedEntity;
            var state = body == null ? WGDenBodyState.None : HasComp<GhostComponent>(body) ? WGDenBodyState.Ghost : WGDenBodyState.Body;
            var home = own.TryGetValue(player.UserId, out var known) ? known.Shard : null;
            return new WGDenPersonRow(player.UserId, player.Name, body is { } there ? Name(there) : "", state, Link(ZoneAt(body)), Link(home), Link(shared.GetValueOrDefault(player.UserId)),
                Link(_homes.PickedBy(player.UserId) ?? home), state == WGDenBodyState.Body ? ThoughtOf(body!.Value) : "");
        }).ToList();
    }

    /// <summary>What somebody holds a thought of, or empty.</summary>
    public string ThoughtOf(EntityUid body) => _gates.ThoughtOf(body)?.ID ?? "";

    /// <summary>The files a zone could go back to. Null if there is no such zone. It asks the disk, so it isn't sent with the rest.</summary>
    public WGDenPanelFilesMessage? Files(Guid id)
    {
        return _shards.TryGetShard(id, out var shard) ? new WGDenPanelFilesMessage(id, _shards.FilesOf(shard).ToList(), shard.File ?? "") : null;
    }

    public WGDenZoneLink? Link(WGShard? shard) => shard == null ? null : new WGDenZoneLink(shard.Id, _homes.NameOf(shard));

    public WGDenLoadRow Load()
    {
        return new WGDenLoadRow((byte) _load.Step, (byte) _load.Own, (byte) _load.Asked, MathF.Round(_load.TickMs, 1), _load.FreeGb is { } free ? MathF.Round(free, 1) : null, MathF.Round(_load.StrainMs, 1));
    }

    /// <param name="open">The shopkeeper whose shelves the viewer has open.</param>
    public WGDenServerDetail Server(NetEntity? open)
    {
        var keepers = _shops.Keepers();
        var shown = open is { } wanted && TryGetEntity(wanted, out var uid) ? _shops.Keeper(uid.Value) : null;
        return new WGDenServerDetail
        {
            Ready = _shards is { Ready: true, Listed: true },
            Awake = _shards.Shards.Count(shard => StateOf(shard) is WGDenZoneState.Awake or WGDenZoneState.Saving),
            Asleep = _shards.Shards.Count(shard => StateOf(shard) == WGDenZoneState.Asleep),
            Busy = _shards.Shards.Count(shard => StateOf(shard) is WGDenZoneState.Queued or WGDenZoneState.Building or WGDenZoneState.GoingToSleep or WGDenZoneState.GoingAway),
            Homes = _homes.All().Count(),
            Online = _players.PlayerCount,
            Limits = _load.Limits().Select(limit => new WGDenLimitRow(limit.TickMs, limit.FreeGb)).ToList(),
            EmptySeconds = _cfg.GetCVar(WGShardCVars.EmptySeconds),
            SaveMinutes = _cfg.GetCVar(WGShardCVars.BlinkMinutes),
            EventMinutes = _cfg.GetCVar(WGDenCVars.EventMinutes),
            ResetHours = _cfg.GetCVar(WGDenCVars.ResetHours),
            Planned = _events.Planned.Select(Planned).ToList(),
            Keepers = keepers.ConvertAll(keeper =>
            {
                var goods = _shops.Goods(keeper);
                return new WGDenKeeperRow(GetNetEntity(keeper), _shops.NameOf(keeper), goods.Count, goods.Sum(one => one.Left), _shops.Wants(keeper), _shops.Buys(keeper));
            }),
            Open = shown is { } keeper2 ? GetNetEntity(keeper2) : null,
            Goods = shown is { } keeper3 ? _shops.Goods(keeper3).ConvertAll(one => new WGDenGoodsRow(one.Name, one.Left, one.Price)) : new List<WGDenGoodsRow>(),
        };
    }
}
