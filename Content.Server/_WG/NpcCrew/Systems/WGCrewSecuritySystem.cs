using System.Linq;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server.Shuttles.Events;
using Content.Shared._Mono.Company;
using Content.Shared._Mono.CorticalBorer;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.PAI;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>Checks boarding and docking authorization independently of nearby players or radio operators.</summary>
public sealed partial class WGCrewSecuritySystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private WGCrewAlertSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private WGCrewSystem _crews = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;
    [Dependency] private WGCrewCommsSystem _comms = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private WGGunnerDutySystem _gunners = default!;
    [Dependency] private WGCrewConductSystem _conduct = default!;
    private float _timer;

    /// <summary>The <see cref="MobAggroSystem"/> owner of the hostility a crewman's boarding rule gives it on a visitor.</summary>
    public const string AggroOwner = "crew-security";

    // Scratch collections for the 1 Hz sweep, cleared at the start of each pass.
    private readonly HashSet<(EntityUid Crew, EntityUid Visitor)> _present = new();
    private readonly HashSet<(EntityUid Grid, string Group, EntityUid Visitor)> _strangers = new();
    private readonly HashSet<(EntityUid Grid, string Group, EntityUid Visitor)> _seen = new();
    private readonly List<(EntityUid Uid, EntityUid Grid, WGCrewComponent Member, WGCrewSecurityComponent Rules)> _guards = new();
    private readonly Dictionary<EntityUid, List<EntityUid>> _people = new();
    private readonly Stack<List<EntityUid>> _peopleLists = new();
    private readonly List<KeyValuePair<(EntityUid Grid, string Group, EntityUid Visitor), TimeSpan>> _dockScratch = new();
    private readonly List<EntityUid> _claimed = new();
    private readonly HashSet<(EntityUid Crew, EntityUid Visitor)> _boarders = new();
    private readonly Dictionary<(EntityUid Grid, string Group, EntityUid Visitor), TimeSpan> _hostileDocks = new();
    private readonly HashSet<EntityUid> _aiRemotes = new();

    /// <summary>Strangers a Warn crew has noticed aboard: when their time to leave runs out, and whether it has.</summary>
    private readonly Dictionary<(EntityUid Grid, string Group, EntityUid Visitor), (TimeSpan Deadline, bool Turned)> _warned = new();

    /// <summary>Whether a warned stranger stayed past its time and the crew's fighters turned on it.</summary>
    public bool OverstayedWarning(EntityUid grid, string group, EntityUid visitor) =>
        _warned.TryGetValue((grid, group, visitor), out var warning) && warning.Turned;

    /// <summary>Whether the crew member has a visitor explicitly marked hostile by its boarding rule.</summary>
    public bool HasThreat(EntityUid crew) => _aggro.HasAny(crew, AggroOwner);

    /// <summary>Whether the current security rule explicitly targets this visitor.</summary>
    public bool IsHostileVisitor(EntityUid crew, EntityUid visitor) => _aggro.Has(crew, visitor, AggroOwner);

    /// <summary>Whether any crewman standing on this grid holds a visitor hostile under its boarding rule.</summary>
    public bool OwnsHostile(EntityUid grid, EntityUid visitor)
    {
        var query = EntityQueryEnumerator<WGCrewSecurityComponent, MobAggroComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.GridUid == grid && _aggro.Has(uid, visitor, AggroOwner))
                return true;
        }
        return false;
    }

    /// <summary>Explicit docking hostility overrides faction friendship for the current ship threat.</summary>
    public bool IsHostileDockingTarget(EntityUid grid, string group, EntityUid visitor) =>
        _hostileDocks.TryGetValue((grid, group, visitor), out var until) && _timing.CurTime < until;

    /// <summary>Living physical visitors can board; portable AI minds and ship AI infrastructure cannot.</summary>
    public bool IsBoardingCandidate(EntityUid visitor) => IsBoardingCandidate(visitor, null);

    private bool IsBoardingCandidate(EntityUid visitor, HashSet<EntityUid>? aiRemotes)
    {
        // AI devices use MobState for possession even though they are equipment, not boarding bodies.
        if (TerminatingOrDeleted(visitor) || !HasComp<MobStateComponent>(visitor) || !_mobs.IsAlive(visitor)
            || HasComp<PAIComponent>(visitor) || HasComp<BorgBrainComponent>(visitor)
            || HasComp<StationAiHeldComponent>(visitor) || HasComp<StationAiCoreComponent>(visitor))
            return false;
        return !(aiRemotes ?? AiRemotes()).Contains(visitor);
    }

    /// <summary>A cortical borer: never welcome aboard, whatever the ship's command or the zone says.</summary>
    public bool IsAlwaysHostile(EntityUid visitor) => HasComp<CorticalBorerComponent>(visitor);

    /// <summary>
    /// An animal that is no threat to the crewman, such as a mouse from a vent: not a person, a cyborg or a borer, and
    /// of no faction hostile to its either way. Crew leave these alone rather than warn, report or shoot them.
    /// </summary>
    public bool IsFauna(EntityUid crew, EntityUid visitor)
    {
        if (HasComp<HumanoidAppearanceComponent>(visitor) || HasComp<BorgChassisComponent>(visitor) || IsAlwaysHostile(visitor))
            return false;
        if (!TryComp<NpcFactionMemberComponent>(visitor, out var theirs) || !TryComp<NpcFactionMemberComponent>(crew, out var ours))
            return true;
        return !_factions.IsMemberOfAny(crew, theirs.HostileFactions) && !_factions.IsMemberOfAny(visitor, ours.HostileFactions);
    }

    /// <summary>Every station AI core's remote body.</summary>
    private HashSet<EntityUid> AiRemotes()
    {
        var remotes = _aiRemotes;
        remotes.Clear();
        var cores = EntityQueryEnumerator<StationAiCoreComponent>();
        while (cores.MoveNext(out _, out var core))
        {
            if (core.RemoteEntity is { } remote)
                remotes.Add(remote);
        }
        return remotes;
    }

    /// <summary>Acts on a personally observed or received contact, preserving the crew's boarding policy.</summary>
    public void ReceiveSighting(EntityUid uid, EntityUid visitor)
    {
        if (!TryComp<WGCrewComponent>(uid, out var crew) || !TryComp<WGCrewSecurityComponent>(uid, out var rules)
            || !_mobs.IsAlive(uid) || !IsBoardingCandidate(visitor) || IsFauna(uid, visitor) || IsAuthorized(uid, visitor)
            || Transform(uid).GridUid is not { } grid
            || crew.Post is { } post && post.EntityId != grid || Transform(visitor).GridUid != grid)
            return;
        ReceiveSighting(uid, crew, rules, grid, visitor);
    }

    /// <summary>Acts on a sighting whose checks the caller already passed, returning the boarding answer it acted on.</summary>
    private WGCrewSecurityResponse ReceiveSighting(EntityUid uid, WGCrewComponent crew, WGCrewSecurityComponent rules,
        EntityUid grid, EntityUid visitor)
    {
        var boarding = BoardingResponse(uid, visitor, rules);
        if (boarding == WGCrewSecurityResponse.Hostile)
        {
            _aggro.Claim(uid, visitor, AggroOwner);
            var answered = new WGCrewAttackAnsweredEvent(crew.Group, visitor, Sighting: true);
            RaiseLocalEvent(grid, ref answered);
        }
        // A person told to leave has a while to go before the crew's fighters turn on it; animals are let be.
        if (boarding == WGCrewSecurityResponse.Warn
            && (HasComp<ActorComponent>(visitor) || HasComp<HumanoidAppearanceComponent>(visitor)))
        {
            if (_warned.TryAdd((grid, crew.Group, visitor), (_timing.CurTime + rules.WarnTime, false)))
                Challenge(uid, visitor, grid, rules.WarnTime);
        }
        // The crew's cowards don't wait to see how it turns out: a stranger seen aboard is alarm enough, for as long
        // as it is seen.
        if (boarding != WGCrewSecurityResponse.Ignore
            && (HasComp<ActorComponent>(visitor) || HasComp<HumanoidAppearanceComponent>(visitor)))
            _crews.Panic(grid, crew.Group, visitor);
        if (_boarders.Add((uid, visitor)) && HasComp<WGRadioOperatorComponent>(uid))
            Respond(grid, crew.Group, visitor, boarding, docking: false, witness: uid);
        return boarding;
    }

    /// <summary>Re-evaluates visitors after a policy edit without retaining hostility introduced by the old rule.</summary>
    public void Reset(EntityUid crew)
    {
        _aggro.ReleaseAll(crew, AggroOwner);
        _boarders.RemoveWhere(pair => pair.Crew == crew);
        if (TryComp<WGCrewComponent>(crew, out var member) && Transform(crew).GridUid is { } grid)
        {
            foreach (var key in _hostileDocks.Keys.Where(key => key.Grid == grid && key.Group == member.Group).ToArray())
                _hostileDocks.Remove(key);
            foreach (var key in _warned.Keys.Where(key => key.Grid == grid && key.Group == member.Group).ToArray())
                _warned.Remove(key);
            // The gunners keep their chosen target between selections; a docking threat withdrawn here is dropped at once.
            _gunners.Reselect(grid, member.Group);
        }
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DockEvent>(OnDock);
        _timer = _random.NextFloat(); // random phase so the 1 Hz crew sweeps don't share a tick
    }

    /// <summary>Orders to dock authorize that destination, not other ships arriving at this crew.</summary>
    public bool IsOutboundDock(EntityUid grid, string group, EntityUid destination)
    {
        var query = EntityQueryEnumerator<WGCrewComponent, WGPilotDutyComponent, TransformComponent>();
        while (query.MoveNext(out _, out var crew, out var pilot, out var xform))
        {
            if (xform.GridUid == grid && crew.Group == group && pilot.Orders == WGPilotOrder.Dock
                && pilot.DockTarget == destination)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Authorization requires a company of the same faction or an overlapping NPC faction, unless the system commanding
    /// the crew's ship answers first (<see cref="WGCrewAuthorizeEvent"/>).
    /// </summary>
    public bool IsAuthorized(EntityUid crew, EntityUid other)
    {
        // A hull boarders hold has no leave to dock, whatever colours it still shows.
        if (HasComp<WGCrewSeizedHullComponent>(other) || IsAlwaysHostile(other))
            return false;

        if (AskCommand(crew, other).Authorized is { } answer)
            return answer;

        // What the ship came out carrying is its own, whatever faction it is: the Remade a flesh ship brings, say.
        if (TryComp<WGEncounterPassengerComponent>(other, out var passenger)
            && TryComp<WGEncounterComponent>(passenger.Encounter, out var encounter)
            && encounter.Ships.TryGetValue(passenger.Key, out var ship)
            && Transform(crew).GridUid == ship.Grid)
            return true;

        if (TryComp<CompanyComponent>(crew, out var company) && company.CompanyName.Id is not ("" or "None")
            && TryComp<CompanyComponent>(other, out var visitorCompany))
            return WGCompanyFamily.Same(company.CompanyName, visitorCompany.CompanyName);
        return TryComp<NpcFactionMemberComponent>(crew, out var faction)
            && _factions.IsMemberOfAny(other, faction.Factions);
    }

    /// <summary>Whether the system commanding the crewman's ship welcomes someone; false where no such system answers.</summary>
    public bool CommandAuthorizes(EntityUid crew, EntityUid other)
    {
        return AskCommand(crew, other).Authorized == true;
    }

    /// <summary>How this crewman answers an unauthorized visitor: as the ship's command says for where it stands, else by its boarding rule.</summary>
    public WGCrewSecurityResponse BoardingResponse(EntityUid crew, EntityUid visitor, WGCrewSecurityComponent rules)
    {
        if (IsAlwaysHostile(visitor))
            return WGCrewSecurityResponse.Hostile;
        return AskCommand(crew, visitor).Response ?? rules.Boarding;
    }

    /// <summary>Asks the system commanding the crewman's home grid, if any, about a visitor.</summary>
    private WGCrewAuthorizeEvent AskCommand(EntityUid crew, EntityUid other)
    {
        var ev = new WGCrewAuthorizeEvent(crew, other);
        if (_crews.HomeGrid(crew) is { } home)
            RaiseLocalEvent(home, ref ev);
        return ev;
    }

    private void OnDock(DockEvent args)
    {
        Arrived(args.GridAUid, args.GridBUid);
        Arrived(args.GridBUid, args.GridAUid);
    }

    private void Arrived(EntityUid grid, EntityUid visitor)
    {
        var reported = new HashSet<string>();
        var query = EntityQueryEnumerator<WGCrewComponent, WGCrewSecurityComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crew, out var rules, out var xform))
        {
            if (xform.GridUid != grid || HasComp<ActorComponent>(uid) || !_mobs.IsAlive(uid)
                || IsAuthorized(uid, visitor) || IsOutboundDock(grid, crew.Group, visitor))
                continue;
            if (reported.Add(crew.Group))
                Respond(grid, crew.Group, visitor, rules.Docking, docking: true);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _timer += frameTime;
        if (_timer < 1f)
            return;
        _timer = 0;
        if (_hostileDocks.Count > 0)
        {
            _dockScratch.Clear();
            _dockScratch.AddRange(_hostileDocks);
            foreach (var (key, until) in _dockScratch)
            {
                if (_timing.CurTime >= until || TerminatingOrDeleted(key.Grid) || TerminatingOrDeleted(key.Visitor))
                    _hostileDocks.Remove(key);
            }
        }
        var conduct = _conduct;
        conduct.BeginSweep();
        var present = _present;
        var strangers = _strangers;
        var seen = _seen;
        var guards = _guards;
        present.Clear();
        strangers.Clear();
        seen.Clear();
        guards.Clear();
        var query = EntityQueryEnumerator<WGCrewComponent, WGCrewSecurityComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var crew, out var rules, out var xform))
        {
            if (xform.GridUid is not { } grid || !_mobs.IsAlive(uid) || HasComp<ActorComponent>(uid)
                || crew.Post is { } post && post.EntityId != grid)
                continue;
            guards.Add((uid, grid, crew, rules));
        }
        // Visitors are bucketed by grid once, and only on grids that some crew guards.
        var people = _people;
        foreach (var list in people.Values)
        {
            list.Clear();
            _peopleLists.Push(list);
        }
        people.Clear();
        foreach (var guard in guards)
        {
            if (!people.ContainsKey(guard.Grid))
                people[guard.Grid] = _peopleLists.Count > 0 ? _peopleLists.Pop() : new List<EntityUid>();
        }
        if (guards.Count > 0)
        {
            var aiRemotes = AiRemotes();
            var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
            while (mobs.MoveNext(out var person, out _, out var transform))
            {
                if (transform.GridUid is { } grid && people.TryGetValue(grid, out var aboard)
                    && IsBoardingCandidate(person, aiRemotes))
                    aboard.Add(person);
            }
            var crews = _crews;
            foreach (var (uid, grid, member, rules) in guards)
            {
                var group = member.Group;
                foreach (var visitor in people[grid])
                {
                    if (visitor == uid)
                        continue;
                    // One sight check per pair serves both the boarding rule and conduct (guns out aboard).
                    var boarding = !IsFauna(uid, visitor) && !IsAuthorized(uid, visitor) && !crews.SameCrew(uid, visitor);
                    var watched = conduct.Watches(uid, member, rules, grid, visitor);
                    if (!boarding && !watched)
                        continue;
                    var visible = _weapons.CanSee(uid, visitor);
                    if (watched)
                        conduct.Note(uid, grid, group, visitor, visible);
                    if (!boarding)
                        continue;
                    present.Add((uid, visitor));
                    strangers.Add((grid, group, visitor));
                    if (!visible)
                        continue;
                    seen.Add((grid, group, visitor));
                    if (ReceiveSighting(uid, member, rules, grid, visitor) != WGCrewSecurityResponse.Ignore)
                        _comms.Report(uid, visitor);
                }
            }
        }
        conduct.EndSweep();
        LastWarnings(seen);
        CheckWarnings(strangers, seen);
        // A visitor no longer aboard, or a crewman no longer on guard, ends the rule's hostility.
        var claims = EntityQueryEnumerator<WGCrewComponent, MobAggroComponent>();
        while (claims.MoveNext(out var uid, out _, out _))
        {
            _claimed.Clear();
            _aggro.GetTargets(uid, AggroOwner, _claimed);
            foreach (var visitor in _claimed)
            {
                if (!present.Contains((uid, visitor)))
                    _aggro.Release(uid, visitor, AggroOwner);
            }
        }
        _boarders.RemoveWhere(pair => !present.Contains(pair));
    }

    /// <summary>
    /// Turns a crew's fighters on each warned stranger still aboard once its time runs out, and again whenever one of
    /// the crew sees it after that. Strangers who left are forgotten, so coming back starts a new warning.
    /// </summary>
    private void CheckWarnings(HashSet<(EntityUid Grid, string Group, EntityUid Visitor)> aboard,
        HashSet<(EntityUid Grid, string Group, EntityUid Visitor)> seen)
    {
        var now = _timing.CurTime;
        foreach (var (key, warning) in _warned.ToArray())
        {
            if (!aboard.Contains(key) || TerminatingOrDeleted(key.Visitor) || TerminatingOrDeleted(key.Grid))
            {
                _warned.Remove(key);
                continue;
            }

            if (now < warning.Deadline || warning.Turned && !seen.Contains(key))
                continue;

            _crews.AnswerAttack(key.Grid, key.Group, key.Visitor);
            if (warning.Turned)
                continue;

            _warned[key] = (warning.Deadline, true);
            Engaging(key);
            Respond(key.Grid, key.Group, key.Visitor, WGCrewSecurityResponse.Hostile, docking: false);
        }
    }

    private void Respond(EntityUid grid, string group, EntityUid visitor, WGCrewSecurityResponse response, bool docking,
        EntityUid? witness = null)
    {
        if (response == WGCrewSecurityResponse.Ignore)
            return;
        if (docking && response == WGCrewSecurityResponse.Hostile)
        {
            _hostileDocks[(grid, group, visitor)] = _timing.CurTime + TimeSpan.FromSeconds(60);
            _alerts.ReportDockingThreat(grid, group, visitor);
        }
        var ev = new WGCrewSecurityIncidentEvent(grid, group, visitor, response, docking, witness);
        RaiseLocalEvent(grid, ref ev, true);
    }
}

/// <summary>
/// One unauthorized arrival reported to the crew's radio officer. <paramref name="Witness"/> is the radio officer who
/// saw it or heard it on the intercom, when one did.
/// </summary>
[ByRefEvent]
public readonly record struct WGCrewSecurityIncidentEvent(EntityUid Grid, string Group, EntityUid Visitor,
    WGCrewSecurityResponse Response, bool Docking, EntityUid? Witness = null);
