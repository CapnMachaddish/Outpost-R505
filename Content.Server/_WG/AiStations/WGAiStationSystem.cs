using System.Linq;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.AiStations;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.ShipAi;
using Content.Shared.Damage;
using Content.Shared.Doors.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Repairable;
using Content.Shared.Roles.Jobs;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.AiStations;

/// <summary>
/// Marks the grids of mapped stations with whose they are and which other AIs they answer to, and keeps a foreign AI out
/// of their cyborgs. A mapped station is one with a trade station grid: every point of interest and the main station.
/// </summary>
public sealed partial class WGAiStationSystem : EntitySystem
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private StationJobsSystem _stationJobs = default!;

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AiRemoteControllerComponent, InteractionAttemptEvent>(OnCyborgInteraction);
        SubscribeLocalEvent<AiRemoteControllerComponent, WGStationOperateAttemptEvent>(OnCyborgOperate);
    }

    /// <summary>
    /// An AI out in a cyborg works no machine its own core couldn't, but may mend one. Doors open to the cyborg's access,
    /// as for any cyborg.
    /// </summary>
    private void OnCyborgInteraction(Entity<AiRemoteControllerComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target is { } target && !Repairs(ent, target) && Refuses(ent, target))
            args.Cancelled = true;
    }

    /// <summary>A tool let through to mend a machine doesn't run it: verbs, activation and drops on it stay refused.</summary>
    private void OnCyborgOperate(Entity<AiRemoteControllerComponent> ent, ref WGStationOperateAttemptEvent args)
    {
        if (Refuses(ent, args.Target))
            args.Cancelled = true;
    }

    /// <summary>Whether a station is closed to what an AI's cyborg tries, with a word to it if so.</summary>
    private bool Refuses(Entity<AiRemoteControllerComponent> cyborg, EntityUid target)
    {
        return cyborg.Comp.AiHolder != null
            && !HasComp<DoorComponent>(target)
            && _stationAi.WGRefuseStation(cyborg, target);
    }

    /// <summary>Whether something is damaged and the tool in the user's active hand is one that repairs it.</summary>
    private bool Repairs(EntityUid user, EntityUid target)
    {
        return TryComp<RepairableComponent>(target, out var repairable)
            && TryComp<DamageableComponent>(target, out var damageable)
            && damageable.TotalDamage > 0
            && _hands.GetActiveItem(user) is { } tool
            && repairable.Qualities.Any(quality => _tools.HasQuality(tool, quality));
    }

    /// <summary>Whether a cyborg on another side's station is closed to an AI: one it never drove is the station's.</summary>
    public bool RefusesCyborg(EntityUid ai, EntityUid cyborg)
    {
        if (TryComp<WGAiRemoteLinkComponent>(cyborg, out var link) && link.Ai == ai
            || !_stationAi.WGStationForeign(ai, cyborg))
            return false;

        _stationAi.WGTellStationRefusal(ai);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        Refresh();
    }

    /// <summary>Brings every mapped station's mark up to date.</summary>
    private void Refresh()
    {
        // By station, or by grid for a point of interest without one.
        var stations = new Dictionary<EntityUid, List<EntityUid>>();
        var marked = AllEntityQuery<WGTradeStationComponent, MapGridComponent>();
        while (marked.MoveNext(out var grid, out _, out _))
        {
            if (CompOrNull<StationMemberComponent>(grid)?.Station is { } station)
                stations.TryAdd(station, new List<EntityUid>());
            else
                stations[grid] = new List<EntityUid> { grid };
        }

        var members = AllEntityQuery<StationMemberComponent, MapGridComponent>();
        while (members.MoveNext(out var grid, out var member, out _))
        {
            if (stations.TryGetValue(member.Station, out var grids))
                grids.Add(grid);
        }

        var ais = new List<EntityUid>();
        var brains = AllEntityQuery<StationAiHeldComponent>();
        while (brains.MoveNext(out var ai, out _))
        {
            ais.Add(ai);
        }

        var locked = new HashSet<EntityUid>();
        foreach (var (station, grids) in stations)
        {
            NoteMapped(station, grids, ais);
            var factions = Factions(station, grids);
            var admitted = new List<NetEntity>();
            foreach (var ai in ais)
            {
                if (CompOrNull<WGAiStationHomeComponent>(ai)?.Station == station || HoldsJob(ai, station))
                    admitted.Add(GetNetEntity(ai));
            }

            foreach (var grid in grids)
            {
                // A player's ship stays as it is.
                if (HasComp<ShuttleDeedComponent>(grid) || HasComp<ShipOwnershipComponent>(grid))
                    continue;

                locked.Add(grid);
                var mark = EnsureComp<WGAiStationLockComponent>(grid);
                if (mark.Factions.SequenceEqual(factions) && mark.Admitted.SequenceEqual(admitted))
                    continue;

                mark.Factions = factions;
                mark.Admitted = admitted;
                Dirty(grid, mark);
            }
        }

        var old = AllEntityQuery<WGAiStationLockComponent>();
        while (old.MoveNext(out var grid, out _))
        {
            if (!locked.Contains(grid))
                RemCompDeferred<WGAiStationLockComponent>(grid);
        }
    }

    /// <summary>The AIs aboard a station when it is first seen are the ones mapped there.</summary>
    private void NoteMapped(EntityUid station, List<EntityUid> grids, List<EntityUid> ais)
    {
        if (HasComp<WGAiStationSeenComponent>(station))
            return;

        AddComp<WGAiStationSeenComponent>(station);
        foreach (var ai in ais)
        {
            if (Transform(ai).GridUid is { } grid && grids.Contains(grid))
                EnsureComp<WGAiStationHomeComponent>(ai).Station = station;
        }
    }

    /// <summary>Whose a station is: the companies of its grids and of the jobs it offers.</summary>
    private List<string> Factions(EntityUid station, List<EntityUid> grids)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var grid in grids)
        {
            Add(CompOrNull<CompanyComponent>(grid)?.CompanyName.Id);
        }

        if (TryComp<StationJobsComponent>(station, out var jobs))
        {
            foreach (var id in _stationJobs.GetJobs(station, jobs).Keys)
            {
                if (_prototypes.TryIndex(id, out var job))
                    Add(job.AssignedCompany.Id);
            }
        }

        return found.ToList();

        void Add(string? company)
        {
            var family = WGCompanyFamily.Of(company);
            if (family.Length > 0)
                found.Add(family);
        }
    }

    /// <summary>Whether an AI's player holds one of a station's own jobs. A free job, such as Contractor, is nobody's own.</summary>
    private bool HoldsJob(EntityUid ai, EntityUid station)
    {
        if (!TryComp<StationJobsComponent>(station, out var jobs)
            || !_mind.TryGetMind(_stationAi.WGBodyOf(ai), out var mind, out _)
            || !_jobs.MindTryGetJobId(mind, out var held)
            || held is not { } job
            || !_stationJobs.GetJobs(station, jobs).ContainsKey(job))
            return false;

        return job.Id == WGShipAiRules.StationJob
            || _prototypes.TryIndex(job, out var proto) && WGCompanyFamily.Of(proto.AssignedCompany.Id).Length > 0;
    }
}
