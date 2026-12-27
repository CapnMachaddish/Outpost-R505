using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server._WG.ShipShields;
using Content.Server.Shuttles.Components;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._Mono.Company;
using Content.Shared._WG.NpcCrew;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipTactics;

/// <summary>Has NPC-flown warships that fight the same vessel fight it together as a pack; see the module README.</summary>
public sealed partial class WGShipTacticsSystem : EntitySystem
{
    [Dependency] private WGPilotDutySystem _pilots = default!;
    [Dependency] private WGCrewAlertSystem _alerts = default!;
    [Dependency] private WGCrewEscortSystem _escorts = default!;
    [Dependency] private WGCrewShipStatusSystem _status = default!;
    [Dependency] private WGCrewObjectiveSystem _orders = default!;
    [Dependency] private NumobSystem _numob = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>How often packs are worked out and their ships given their places.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>How long a run lasts, and how much faster than its ring a wolf flies one.</summary>
    private static readonly TimeSpan RunLength = TimeSpan.FromSeconds(9);
    private const float RunPace = 1.15f;

    /// <summary>How long a hurt ship stays back, and how long before it may fall back again.</summary>
    private static readonly TimeSpan WithdrawLength = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan WithdrawRest = TimeSpan.FromSeconds(75);

    /// <summary>
    /// The longest a ship of a small pack stays back while its shield is down, and its rest once it is back in: with
    /// nobody to cover it, it comes back when it can take a hit again.
    /// </summary>
    private static readonly TimeSpan SmallWithdrawMost = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan SmallWithdrawRest = TimeSpan.FromSeconds(30);

    /// <summary>The fitness a ship may lose in one run before it breaks the run off.</summary>
    private const float RunLoss = 0.15f;

    /// <summary>The least a play is flown before it may be given up as failing, and how long it is then left alone.</summary>
    private static readonly TimeSpan PlayTrial = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan PlayRest = TimeSpan.FromSeconds(120);

    /// <summary>How often a small pack counts its target's guns against its own.</summary>
    private static readonly TimeSpan OddsInterval = TimeSpan.FromSeconds(5);

    /// <summary>The hull share under which a ship no longer makes runs.</summary>
    private const float RunHull = 0.5f;

    /// <summary>What a ship with its shield down counts for in its pack's strength, against one with it up.</summary>
    private const float ShieldDownFit = 0.75f;

    /// <summary>The fitness under which a ship counts as hurt for the Wheel play.</summary>
    private const float HurtFit = 0.76f;

    /// <summary>A line ship's speed as a share of its attack speed, and the least it circles at.</summary>
    private const float LinePace = 0.4f;
    private const float LineSpeedMin = 4f;

    /// <summary>The least ring radius, for a profile that sets a very short attack range.</summary>
    private const float MinRadius = 200f;

    /// <summary>How long a target's engines are remembered before its thrusters are counted again.</summary>
    private static readonly TimeSpan EngineLifetime = TimeSpan.FromSeconds(5);

    private TimeSpan _next;
    private int _nextPack = 1;

    private readonly List<Fighter> _fighters = new();
    private readonly HashSet<EntityUid> _seen = new();
    private readonly HashSet<int> _directed = new();
    private readonly Dictionary<EntityUid, Member> _members = new();
    private readonly Dictionary<int, Pack> _packs = new();
    private readonly Dictionary<EntityUid, WGTacticRole> _roles = new();
    private readonly Dictionary<EntityUid, WGTacticTemper> _tempers = new();
    private readonly Dictionary<EntityUid, (TimeSpan Until, Vector2? Point)> _engines = new();
    private readonly Dictionary<EntityUid, float> _reach = new();
    private readonly List<EntityUid> _gone = new();

    /// <summary>The doctrine of a crew that has none of its own.</summary>
    private readonly WGShipDoctrineComponent _plain = new();

    /// <summary>A ship attacking this tick: its pilot, what it is attacking, whose it is and how its crew fights.</summary>
    private readonly record struct Fighter(EntityUid Grid, EntityUid Pilot, WGPilotDutyComponent Duty, WGCrewComponent Crew,
        EntityUid Target, string Family, WGShipDoctrineComponent Doctrine);

    /// <summary>A ship's standing in its pack, kept from tick to tick.</summary>
    private sealed class Member
    {
        public EntityUid Pilot;
        public int Pack;
        public string Name = string.Empty;
        public WGTacticRole Role;
        public WGTacticStance Stance;
        public int Ring;

        /// <summary>Its place among the pack's ships of its role.</summary>
        public int Index;

        /// <summary>How bold its crew is, rolled the first time the ship fought.</summary>
        public WGTacticTemper Temper;

        /// <summary>The share of its hull it still has, and how fit it is to fight: its hull, less with its shield down.</summary>
        public float Hull = 1f;
        public float Fit = 1f;
        public bool ShieldDown;

        /// <summary>The side of its hull it was last told to show its target; -1 for its best armed one.</summary>
        public int Facing = -1;
        public TimeSpan Until;
        public TimeSpan NextWithdraw;

        /// <summary>When it fell back, when it may next run in, and how fit it was as its run began.</summary>
        public TimeSpan WithdrewAt;
        public TimeSpan NextRun;
        public float RunFit;

        /// <summary>The vessel it has been sent after away from the pack's fight, until when, and when it may be sent again.</summary>
        public EntityUid? Quarry;
        public TimeSpan HuntUntil;
        public TimeSpan NextHunt;

        /// <summary>The vessel it was called back from and is still on, until it has turned to the pack's target.</summary>
        public EntityUid? Returning;

        /// <summary>Whether its target is hitting it from past its own guns, and how its attempt to close began.</summary>
        public bool Outranged;
        public EntityUid? ClosingOn;
        public TimeSpan ClosingSince;
        public float ClosingFrom;

        /// <summary>How far off it breaks off to, 0 while it hasn't, and when it may again.</summary>
        public float Clear;
        public TimeSpan NextBreak;
    }

    /// <summary>Ships fighting together, and what they have agreed and said.</summary>
    private sealed class Pack
    {
        public int Id;
        public EntityUid? Focus;
        public readonly HashSet<EntityUid> Ships = new();
        public TimeSpan NextRun;
        public int Turn;
        public bool HadEngines;
        public bool Crippled;

        /// <summary>The play being flown, when it is thought over again, and the play an admin or a test holds it to.</summary>
        public WGTacticPlay Play;
        public TimeSpan Rethink;
        public WGTacticPlay? Forced;

        /// <summary>When the play began, the most strength the pack has had in it, and plays given up as failing until a time.</summary>
        public TimeSpan Began;
        public float Best;
        public readonly Dictionary<WGTacticPlay, TimeSpan> Failed = new();

        /// <summary>Whether a small pack's target outguns it, and when the guns are counted again.</summary>
        public bool Outgunned;
        public TimeSpan NextOdds;

        /// <summary>Whether its target's guns carry further than any of its own, and attackers its hunters could not catch until a time.</summary>
        public bool Outreached;
        public readonly Dictionary<EntityUid, TimeSpan> Escaped = new();

        /// <summary>A target the pack has not yet picked a play for.</summary>
        public bool Fresh = true;

        /// <summary>The bearing from the target to the pack when the play began: the side the pack calls its own.</summary>
        public float Axis;

        /// <summary>The way the target was last seen making, turned slowly so stations ahead of it do not whip about.</summary>
        public float? Heading;

        /// <summary>The most ships the pack has had, which its strength is counted against, and how many it had when it last picked a play.</summary>
        public int Most;
        public int Counted;
        public TimeSpan ShadowUntil;
        public TimeSpan RetreatUntil;
        public TimeSpan NextRetreat;
        public TimeSpan NextSwap;
        public int Phase;
        public EntityUid? Bait;

        /// <summary>An unarmed ship of the pack's formation that its screen keeps the target off, and when it is looked for again.</summary>
        public EntityUid? Guarded;
        public TimeSpan NextGuarded;
        public TimeSpan NextLine;
        public string? LastLine;
        public readonly List<Pending> Lines = new();
        public readonly HashSet<string> Said = new();
        public readonly Dictionary<string, TimeSpan> Quiet = new();
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
        SubscribeLocalEvent<WGCrewHullHitEvent>(OnHullHit);
        SubscribeLocalEvent<WGShipShieldAttackedEvent>(OnShieldHit);
    }

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        _members.Clear();
        _packs.Clear();
        _roles.Clear();
        _tempers.Clear();
        _wear.Clear();
        _vitals.Clear();
        _engines.Clear();
        _aims.Clear();
        _fighters.Clear();
        _holders.Clear();
    }

    /// <summary>The role a ship has taken in its pack, or null when it is in no fight.</summary>
    public WGTacticRole? RoleOf(EntityUid grid) => _members.TryGetValue(grid, out var member) ? member.Role : null;

    /// <summary>What a ship of a pack is doing, or null when it is in no fight.</summary>
    public WGTacticStance? StanceOf(EntityUid grid) => _members.TryGetValue(grid, out var member) ? member.Stance : null;

    /// <summary>The ships fighting beside a ship, itself included; empty when it is in no fight.</summary>
    public IReadOnlyCollection<EntityUid> PackOf(EntityUid grid)
    {
        return _members.TryGetValue(grid, out var member) && _packs.TryGetValue(member.Pack, out var pack)
            ? pack.Ships
            : Array.Empty<EntityUid>();
    }

    /// <summary>The vessel a ship's pack has agreed to fight, if it is in one.</summary>
    public EntityUid? FocusOf(EntityUid grid)
    {
        return _members.TryGetValue(grid, out var member) && _packs.TryGetValue(member.Pack, out var pack) ? pack.Focus : null;
    }

    /// <summary>How bold a ship's crew is, or null when it is in no fight.</summary>
    public WGTacticTemper? TemperOf(EntityUid grid) => _members.TryGetValue(grid, out var member) ? member.Temper : null;

    /// <summary>Gives a ship a temper in place of the one it rolled, for admins and tests. False when it is in no fight.</summary>
    public bool SetTemper(EntityUid grid, WGTacticTemper temper)
    {
        if (!_members.TryGetValue(grid, out var member))
            return false;

        _tempers[grid] = member.Temper = temper;
        // A ship made anything but reckless goes back to its place.
        if (member.Stance == WGTacticStance.Ram)
            member.Stance = WGTacticStance.Ring;
        return true;
    }

    /// <summary>What a fighting ship is doing in its pack, for the admin command.</summary>
    public readonly record struct Report(EntityUid Grid, string Name, int Pack, WGTacticPlay Play, WGTacticRole Role,
        WGTacticStance Stance, WGTacticTemper Temper);

    /// <summary>Every ship fighting in a pack right now.</summary>
    public IEnumerable<Report> Fighting()
    {
        foreach (var (grid, member) in _members)
        {
            if (_packs.TryGetValue(member.Pack, out var pack))
                yield return new Report(grid, member.Name, pack.Id, pack.Play, member.Role, member.Stance, member.Temper);
        }
    }

    /// <summary>The play a ship's pack is flying, or null when it is in no fight.</summary>
    public WGTacticPlay? PlayOf(EntityUid grid)
    {
        return _members.TryGetValue(grid, out var member) && _packs.TryGetValue(member.Pack, out var pack) ? pack.Play : null;
    }

    /// <summary>
    /// Holds a ship's pack to one play whatever its doctrine, or with null gives the choice back. False when the ship
    /// is in no fight. For admins and tests.
    /// </summary>
    public bool ForcePlay(EntityUid grid, WGTacticPlay? play)
    {
        if (!_members.TryGetValue(grid, out var member) || !_packs.TryGetValue(member.Pack, out var pack))
            return false;

        pack.Forced = play;
        pack.Rethink = TimeSpan.Zero;
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Interval;
        Plan(now);
    }

    /// <summary>Works out the packs afresh and gives every fighting ship its place. Public so a test can step it.</summary>
    public void Plan(TimeSpan now)
    {
        Gather();
        var packs = Group(now);
        _seen.Clear();
        _directed.Clear();
        foreach (var (pack, ships) in packs)
        {
            _directed.Add(pack.Id);
            Direct(pack, ships, now);
            foreach (var ship in ships)
                _seen.Add(ship.Grid);
        }

        Release(now);
        Defend(now);
        Mend();
        AimGuns();
        foreach (var pack in _packs.Values)
            Speak(pack, now);
    }

    /// <summary>
    /// Lists the ships attacking right now: an NPC pilot at the helm circling a vessel to fight it, on an armed ship
    /// with no player aboard. A ship that runs from attackers, or has no guns to bring, is left to itself.
    /// </summary>
    private void Gather()
    {
        _fighters.Clear();
        _seen.Clear();
        _runners.Clear();
        _holders.Clear();
        var pilots = EntityQueryEnumerator<WGPilotDutyComponent, WGCrewComponent, TransformComponent>();
        while (pilots.MoveNext(out var uid, out var duty, out var crew, out var xform))
        {
            if (crew.Duty == WGCrewDuties.Pilot && xform.GridUid is { } flown && !HasComp<ActorComponent>(uid) && _mobs.IsAlive(uid))
                Note(uid, flown, duty);

            if (crew.Duty == WGCrewDuties.Pilot && duty.FleeAttackers && xform.GridUid is { } runner)
                _runners.Add(runner);

            if (crew.Duty != WGCrewDuties.Pilot || duty.FleeAttackers || xform.GridUid is not { } grid
                || _pilots.AttackedGrid(duty) is not { } target || target == grid || TerminatingOrDeleted(target)
                || HasComp<ActorComponent>(uid) || !_mobs.IsAlive(uid)
                || Transform(target).MapID != xform.MapID || !HasComp<MapGridComponent>(target))
                continue;

            if (_status.GunCount(grid) <= 0 || !_alerts.NpcFlown(grid) || !_seen.Add(grid))
                continue;

            var family = WGCompanyFamily.Of(CompOrNull<CompanyComponent>(grid)?.CompanyName.Id);
            _fighters.Add(new Fighter(grid, uid, duty, crew, target, family, CompOrNull<WGShipDoctrineComponent>(uid) ?? _plain));
        }
    }

    /// <summary>
    /// Sorts the fighters into packs: ships of one formation whatever each is attacking, and ships of one faction
    /// attacking the same vessel, with those it has sent after another. A pack keeps its number while any of its ships
    /// fights on.
    /// </summary>
    private List<(Pack Pack, List<Fighter> Ships)> Group(TimeSpan now)
    {
        var count = _fighters.Count;
        var root = new int[count];
        for (var i = 0; i < count; i++)
            root[i] = i;

        int Find(int i)
        {
            while (root[i] != i)
                i = root[i] = root[root[i]];
            return i;
        }

        for (var i = 0; i < count; i++)
        {
            for (var j = i + 1; j < count; j++)
            {
                var (a, b) = (_fighters[i], _fighters[j]);
                // Formation partners that have turned on each other are no pack.
                if (a.Target == b.Grid || b.Target == a.Grid)
                    continue;

                if (_escorts.AreInFormation(a.Grid, b.Grid)
                    || a.Target == b.Target && a.Family.Length > 0 && a.Family == b.Family && !Away(a.Grid) && !Away(b.Grid))
                    root[Find(i)] = Find(j);
            }
        }

        // A ship sent off after another vessel, or on its way back, stays with the largest part of the pack that sent it.
        for (var i = 0; i < count; i++)
        {
            if (!Away(_fighters[i].Grid))
                continue;

            var pack = _members[_fighters[i].Grid].Pack;
            var mates = Enumerable.Range(0, count).Where(j => j != i && _members.TryGetValue(_fighters[j].Grid, out var mate) && mate.Pack == pack
                                                             && _fighters[j].Target != _fighters[i].Grid && _fighters[i].Target != _fighters[j].Grid).ToList();
            if (mates.Count > 0 && !mates.Any(j => !Away(_fighters[j].Grid) && Find(j) == Find(i)))
                root[Find(i)] = mates.GroupBy(Find).OrderByDescending(g => g.Count(j => !Away(_fighters[j].Grid))).First().Key;
        }

        var groups = new Dictionary<int, List<Fighter>>();
        for (var i = 0; i < count; i++)
        {
            var key = Find(i);
            if (!groups.TryGetValue(key, out var ships))
                groups[key] = ships = new List<Fighter>();
            ships.Add(_fighters[i]);
        }

        var result = new List<(Pack, List<Fighter>)>();
        var taken = new HashSet<int>();
        // Larger groups choose first, so a pack that splits stays with most of its ships.
        foreach (var ships in groups.Values.OrderByDescending(g => g.Count).ThenBy(g => g.Min(s => s.Grid.Id)))
        {
            // The pack most of these ships were in a moment ago, if another group has not kept it.
            var id = ships.Where(s => _members.ContainsKey(s.Grid)).GroupBy(s => _members[s.Grid].Pack)
                .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault(p => _packs.ContainsKey(p) && !taken.Contains(p));
            if (id == 0 || !_packs.TryGetValue(id, out var pack))
            {
                pack = new Pack { Id = _nextPack++, NextRun = now + RunGap(Leader(ships).Doctrine) };
                _packs[pack.Id] = pack;
            }

            taken.Add(pack.Id);
            ships.Sort((a, b) => a.Grid.Id.CompareTo(b.Grid.Id));
            result.Add((pack, ships));
        }

        return result;
    }

    /// <summary>Gives a pack its target and a play, each of its ships a role, a stance and a place in the play, and flies them.</summary>
    private void Direct(Pack pack, List<Fighter> ships, TimeSpan now)
    {
        var before = pack.Ships.ToList();
        pack.Ships.Clear();
        foreach (var ship in ships)
            pack.Ships.Add(ship.Grid);

        pack.Most = Math.Max(pack.Most, ships.Count);
        Mourn(pack, before, ships, now);
        var leader = Leader(ships);
        Focus(pack, ships, leader, now);

        var wolves = ships.Count(s => Classify(s.Grid) == WGTacticRole.Wolf);
        var lines = ships.Count - wolves;
        var (wolf, line) = (0, 0);
        foreach (var ship in ships)
        {
            var member = Enlist(ship, pack);
            member.Index = member.Role == WGTacticRole.Wolf ? wolf++ : line++;
            member.Ring = member.Role == WGTacticRole.Wolf ? WGPackGeometry.Ring(member.Index, wolves) : 0;
            member.ShieldDown = ShieldDown(ship.Grid);
            member.Hull = _status.HullShare(ship.Grid);
            member.Fit = member.Hull * (member.ShieldDown ? ShieldDownFit : 1f);
        }

        Hunt(pack, ships, leader, now);
        Ranges(pack, ships, now);
        Engines(pack, ships, now);
        var scene = Survey(pack, ships, leader, now);
        Choose(pack, ships, wolves, lines, leader, scene, now);
        Stances(pack, ships, leader, scene, now);
        Announce(pack, ships, now);

        var slots = new Slot[ships.Count];
        for (var i = 0; i < ships.Count; i++)
            slots[i] = Place(pack, ships[i], _members[ships[i].Grid], leader.Doctrine, wolves, lines, scene);

        // Ships circling one target in one lane space themselves out; a ship on a station has its own place.
        var paces = new float[ships.Count];
        Array.Fill(paces, 1f);
        foreach (var lane in Enumerable.Range(0, ships.Count).Where(i => slots[i].Station == null && slots[i].Lane >= 0)
                     .GroupBy(i => (ships[i].Target, slots[i].Lane)))
        {
            var members = lane.ToList();
            var clockwise = slots[members[0]].Clockwise;
            var centre = Centre(lane.Key.Target);
            var bearings = members.Select(i => (float) (_transform.GetWorldPosition(ships[i].Grid) - centre).ToAngle().Theta).ToList();
            var gaps = WGPackGeometry.Gaps(bearings, clockwise);
            for (var i = 0; i < members.Count; i++)
                paces[members[i]] = WGPackGeometry.Pace(gaps[i].Ahead, gaps[i].Behind, members.Count);
        }

        for (var i = 0; i < ships.Count; i++)
            Fly(ships[i], _members[ships[i].Grid], slots[i], paces[i]);
    }

    /// <summary>The middle of a hull in world space, the point its attackers' pilots circle.</summary>
    private Vector2 Centre(EntityUid grid)
    {
        var local = TryComp<MapGridComponent>(grid, out var hull) ? hull.LocalAABB.Center : Vector2.Zero;
        return Vector2.Transform(local, _transform.GetWorldMatrix(grid));
    }

    /// <summary>A hull's role by its size, taken once: a ship shot to pieces fights on in the role it came with.</summary>
    private WGTacticRole Classify(EntityUid grid)
    {
        if (_roles.TryGetValue(grid, out var role))
            return role;

        var tiles = TryComp<MapGridComponent>(grid, out var hull) ? _maps.GetFilledTileCount((grid, hull)) : 0;
        return _roles[grid] = WGPackGeometry.Role(tiles);
    }

    /// <summary>How bold a ship's crew is, rolled once from its doctrine's weights: a ship keeps its temper from fight to fight.</summary>
    private WGTacticTemper Temper(Fighter ship)
    {
        if (_tempers.TryGetValue(ship.Grid, out var temper))
            return temper;

        var tempers = ship.Doctrine.Tempers.Keys.OrderBy(key => key).ToList();
        var pick = WGPackGeometry.Pick(tempers.Select(key => ship.Doctrine.Tempers[key]).ToList(), _random.NextFloat());
        return _tempers[ship.Grid] = pick >= 0 ? tempers[pick] : WGTacticTemper.Steady;
    }

    /// <summary>A ship's standing in a pack, made on its first tick in a fight; a pilot who took the helm over takes it up.</summary>
    private Member Enlist(Fighter ship, Pack pack)
    {
        if (!_members.TryGetValue(ship.Grid, out var member))
        {
            _members[ship.Grid] = member = new Member { Role = Classify(ship.Grid), Name = Name(ship.Grid), Temper = Temper(ship) };
            _numob.Log(ship.Pilot, $"ShipTemper{member.Temper}");
        }

        // A pilot who has handed the helm over gives up the pack's plan with it.
        if (member.Pilot != ship.Pilot)
            Unplan(member.Pilot);

        member.Pilot = ship.Pilot;
        member.Pack = pack.Id;
        return member;
    }

    /// <summary>
    /// The pack's target is one of the vessels its ships are on, picked as its leader's doctrine says, the one it had
    /// before on a tie. Every pilot and gunner is told; the captain and the guns take it up only where their own rules
    /// let them fight it.
    /// </summary>
    private void Focus(Pack pack, List<Fighter> ships, Fighter leader, TimeSpan now)
    {
        foreach (var ship in ships)
        {
            if (_members.TryGetValue(ship.Grid, out var back) && (back.Returning != ship.Target || ship.Target == pack.Focus))
                back.Returning = null;
        }

        // A ship sent off after another vessel, or not yet back from it, has no say in what the rest fight.
        var main = Main(ships);
        var on = main.GroupBy(s => s.Target);
        var middle = Middle(main);
        var ranked = leader.Doctrine.Focus switch
        {
            WGTacticFocus.Weakest => on.OrderBy(g => _status.HullShare(g.Key)),
            WGTacticFocus.Strongest => on.OrderByDescending(g => _status.GunCount(g.Key)),
            WGTacticFocus.Nearest => on.OrderBy(g => (Centre(g.Key) - middle).LengthSquared()),
            _ => on.OrderByDescending(g => g.Count()),
        };
        var focus = ranked.ThenByDescending(g => g.Key == pack.Focus).ThenBy(g => g.Key.Id).First().Key;
        if (ships.Count <= WGPackGeometry.SmallPack && NearerShooter(main, focus, middle) is { } nearer)
            focus = nearer;

        if (pack.Focus != focus)
        {
            var changed = pack.Focus != null;
            pack.Focus = focus;
            pack.Said.Clear();
            pack.HadEngines = false;
            pack.Crippled = false;
            pack.Fresh = true;
            pack.Failed.Clear();
            pack.Outgunned = false;
            pack.NextOdds = TimeSpan.Zero;
            pack.Heading = null;
            pack.Bait = null;
            if (changed && ships.Count > 1)
                Say(pack, leader.Grid, "focus", now, quiet: 30f, foe: focus);
        }

        foreach (var ship in ships)
            ship.Duty.FocusTarget = QuarryOf(ship.Grid) ?? focus;
    }

    /// <summary>
    /// The nearest vessel firing on a small pack that is much nearer than its target, so one or two ships don't circle
    /// one enemy while another takes them apart. Null for ships sent at their target by order.
    /// </summary>
    private EntityUid? NearerShooter(List<Fighter> ships, EntityUid focus, Vector2 middle)
    {
        if (ships.Any(s => _orders.HasAttackOrder(s.Grid, s.Target)))
            return null;

        EntityUid? nearest = null;
        var best = (Centre(focus) - middle).Length() / WGPackGeometry.ThreatNearer;
        foreach (var ship in ships)
        {
            foreach (var foe in _alerts.GetHostileShips(ship.Grid, ship.Crew.Group))
            {
                if (foe == focus || !_alerts.FiredShipGuns(ship.Grid, ship.Crew.Group, foe))
                    continue;

                var distance = (Centre(foe) - middle).Length();
                if (distance >= best)
                    continue;

                best = distance;
                nearest = foe;
            }
        }

        return nearest;
    }

    /// <summary>The middle of a pack's ships in world space.</summary>
    private Vector2 Middle(List<Fighter> ships)
    {
        var sum = Vector2.Zero;
        foreach (var ship in ships)
            sum += _transform.GetWorldPosition(ship.Grid);
        return sum / ships.Count;
    }

    /// <summary>Whether the target can still run, and where on it the pack's wolves aim to stop it.</summary>
    private void Engines(Pack pack, List<Fighter> ships, TimeSpan now)
    {
        if (pack.Focus is not { } focus)
            return;

        var working = EnginePoint(focus, now) != null;
        if (working)
        {
            pack.HadEngines = true;
            pack.Crippled = false;
            return;
        }

        if (!pack.HadEngines || pack.Crippled)
            return;

        pack.Crippled = true;
        if (pack.Said.Add("crippled"))
            Say(pack, Leader(ships).Grid, "crippled", now);
    }

    /// <summary>The middle of a ship's working main thrusters, in its own frame; null when it has none left.</summary>
    private Vector2? EnginePoint(EntityUid target, TimeSpan now)
    {
        if (_engines.TryGetValue(target, out var known) && now < known.Until)
            return known.Point;

        if (_engines.Count > 256)
            _engines.Clear();

        // Thrusters by the way they push, as ThrusterSystem counts them; the main engines are the side with the most thrust.
        Span<Vector2> sums = stackalloc Vector2[4];
        Span<float> thrust = stackalloc float[4];
        Span<int> counts = stackalloc int[4];
        var thrusters = EntityQueryEnumerator<ThrusterComponent, TransformComponent>();
        while (thrusters.MoveNext(out _, out var thruster, out var xform))
        {
            if (xform.GridUid != target || thruster.Type != ThrusterType.Linear || !thruster.IsOn)
                continue;

            var direction = (int) xform.LocalRotation.GetCardinalDir() / 2;
            sums[direction] += xform.LocalPosition;
            thrust[direction] += thruster.Thrust;
            counts[direction]++;
        }

        var main = -1;
        for (var i = 0; i < 4; i++)
        {
            if (counts[i] > 0 && (main < 0 || thrust[i] > thrust[main]))
                main = i;
        }

        Vector2? point = main >= 0 ? sums[main] / counts[main] : null;
        _engines[target] = (now + EngineLifetime, point);
        return point;
    }

    /// <summary>How far a ship's guns carry, from its gunners' own measure; 0 when nobody has measured.</summary>
    private float Reach(EntityUid grid) => _reach.GetValueOrDefault(grid);

    /// <summary>
    /// Gives every gunner of a fighting ship its pack's target and, where the crew is good enough to pick its shots,
    /// the part of it the ship's doctrine aims for in its role; clears both from ships out of the fight.
    /// </summary>
    private void AimGuns()
    {
        _reach.Clear();
        var now = _timing.CurTime;
        var gunners = EntityQueryEnumerator<WGGunnerDutyComponent, WGCrewComponent, TransformComponent>();
        while (gunners.MoveNext(out _, out var duty, out var crew, out var xform))
        {
            if (xform.GridUid is not { } grid || !_members.TryGetValue(grid, out var member)
                || !_packs.TryGetValue(member.Pack, out var pack) || pack.Focus is not { } focus)
            {
                duty.Focus = null;
                duty.AimPoint = null;
                continue;
            }

            if (duty.Reach < float.MaxValue)
                _reach[grid] = MathF.Max(_reach.GetValueOrDefault(grid), duty.Reach);

            focus = member.Quarry ?? focus;
            duty.Focus = focus;
            var doctrine = CompOrNull<WGShipDoctrineComponent>(member.Pilot) ?? _plain;
            var aim = member.Role == WGTacticRole.Wolf ? doctrine.WolfAim : doctrine.LineAim;
            duty.AimPoint = WGCrewSkills.Effective(crew) >= WGCrewSkill.Regular ? AimPoint(aim, focus, grid, now) : null;
        }
    }

    /// <summary>Gives ships that have left the fight their own flying back, and forgets packs with nobody left.</summary>
    private void Release(TimeSpan now)
    {
        _gone.Clear();
        foreach (var (grid, member) in _members)
        {
            if (_seen.Contains(grid))
                continue;

            _gone.Add(grid);
            Unplan(member.Pilot);
        }

        foreach (var grid in _gone)
        {
            _members.Remove(grid);
            if (!TerminatingOrDeleted(grid))
                continue;

            _roles.Remove(grid);
            _tempers.Remove(grid);
            _wear.Remove(grid);
            _vitals.Remove(grid);
        }

        // A ship that left a fight whole and was deleted later is forgotten here; a pooled test server never restarts the round.
        if (_roles.Count > 256)
        {
            foreach (var grid in _roles.Keys.ToArray())
            {
                if (!TerminatingOrDeleted(grid))
                    continue;

                _roles.Remove(grid);
                _tempers.Remove(grid);
                _wear.Remove(grid);
                _vitals.Remove(grid);
            }
        }

        // A pack not directed this tick has no ships left, or its ships went over to another pack when two merged.
        foreach (var id in _packs.Keys.ToArray())
        {
            if (!_directed.Contains(id))
                _packs.Remove(id);
        }
    }

    /// <summary>Gives a pilot his own flying back: no pack target and the profile's attack orbit.</summary>
    private void Unplan(EntityUid pilot)
    {
        if (!TryComp<WGPilotDutyComponent>(pilot, out var duty))
            return;

        duty.FocusTarget = null;
        _pilots.SetAttackPlan((pilot, duty), null, null, false);
        _pilots.SetAttackStation((pilot, duty), null);
        _pilots.SetAttackFacing((pilot, duty), null);
        _pilots.SetAttackRam((pilot, duty), false);
    }

    /// <summary>The ship that speaks for a pack: a line ship if it has one, else its first.</summary>
    private Fighter Leader(List<Fighter> ships)
    {
        foreach (var ship in ships)
        {
            if (Classify(ship.Grid) == WGTacticRole.Line)
                return ship;
        }

        return ships[0];
    }
}
