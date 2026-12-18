using System.Linq;
using System.Numerics;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Shuttles.Components;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._Mono.Company;
using Content.Shared._WG.NpcCrew;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map.Components;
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
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>How often packs are worked out and their ships given their places.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>The least and most seconds between one wolf's run and the next wolf's.</summary>
    private const float RunGapMin = 14f;
    private const float RunGapMax = 22f;

    /// <summary>How long a run lasts, and how much faster than its ring a wolf flies one.</summary>
    private static readonly TimeSpan RunLength = TimeSpan.FromSeconds(9);
    private const float RunPace = 1.15f;

    /// <summary>How long a hurt ship stays back, and how long before it may fall back again.</summary>
    private static readonly TimeSpan WithdrawLength = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan WithdrawRest = TimeSpan.FromSeconds(75);

    /// <summary>The hull share under which a ship falls back, and under which it no longer makes runs.</summary>
    private const float WithdrawHull = 0.7f;
    private const float RunHull = 0.5f;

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
    private readonly Dictionary<EntityUid, (TimeSpan Until, Vector2? Point)> _engines = new();
    private readonly Dictionary<EntityUid, float> _reach = new();
    private readonly List<EntityUid> _gone = new();

    /// <summary>A ship attacking this tick: its pilot, what it is attacking and whose it is.</summary>
    private readonly record struct Fighter(EntityUid Grid, EntityUid Pilot, WGPilotDutyComponent Duty, WGCrewComponent Crew,
        EntityUid Target, string Family);

    /// <summary>A ship's standing in its pack, kept from tick to tick.</summary>
    private sealed class Member
    {
        public EntityUid Pilot;
        public int Pack;
        public string Name = string.Empty;
        public WGTacticRole Role;
        public WGTacticStance Stance;
        public int Ring;
        public TimeSpan Until;
        public TimeSpan NextWithdraw;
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
    }

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        _members.Clear();
        _packs.Clear();
        _roles.Clear();
        _engines.Clear();
        _fighters.Clear();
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
        var pilots = EntityQueryEnumerator<WGPilotDutyComponent, WGCrewComponent, TransformComponent>();
        while (pilots.MoveNext(out var uid, out var duty, out var crew, out var xform))
        {
            if (crew.Duty != WGCrewDuties.Pilot || duty.FleeAttackers || xform.GridUid is not { } grid
                || _pilots.AttackedGrid(duty) is not { } target || target == grid || TerminatingOrDeleted(target)
                || HasComp<ActorComponent>(uid) || !_mobs.IsAlive(uid)
                || Transform(target).MapID != xform.MapID || !HasComp<MapGridComponent>(target))
                continue;

            if (_status.GunCount(grid) <= 0 || !_alerts.NpcFlown(grid) || !_seen.Add(grid))
                continue;

            var family = WGCompanyFamily.Of(CompOrNull<CompanyComponent>(grid)?.CompanyName.Id);
            _fighters.Add(new Fighter(grid, uid, duty, crew, target, family));
        }
    }

    /// <summary>
    /// Sorts the fighters into packs: ships of one formation whatever each is attacking, and ships of one faction
    /// attacking the same vessel. A pack keeps its number while any of its ships fights on.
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

                if (_escorts.AreInFormation(a.Grid, b.Grid) || a.Target == b.Target && a.Family.Length > 0 && a.Family == b.Family)
                    root[Find(i)] = Find(j);
            }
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
                pack = new Pack { Id = _nextPack++, NextRun = now + RunGap() };
                _packs[pack.Id] = pack;
            }

            taken.Add(pack.Id);
            ships.Sort((a, b) => a.Grid.Id.CompareTo(b.Grid.Id));
            result.Add((pack, ships));
        }

        return result;
    }

    /// <summary>Gives a pack its target and each of its ships a role, a ring and a stance, and flies them.</summary>
    private void Direct(Pack pack, List<Fighter> ships, TimeSpan now)
    {
        var before = pack.Ships.ToList();
        pack.Ships.Clear();
        foreach (var ship in ships)
            pack.Ships.Add(ship.Grid);

        Mourn(pack, before, ships, now);
        Focus(pack, ships, now);

        var wolves = 0;
        foreach (var ship in ships)
        {
            var member = Enlist(ship, pack);
            if (member.Role == WGTacticRole.Wolf)
                member.Ring = WGPackGeometry.Ring(wolves++, ships.Count(s => Classify(s.Grid) == WGTacticRole.Wolf));
        }

        Engines(pack, ships, now);
        Stances(pack, ships, now);
        Announce(pack, ships, now);

        // Ships of a ring round the same target space themselves out; each ring and target is paced on its own.
        foreach (var ring in ships.GroupBy(s => (s.Target, _members[s.Grid].Role, _members[s.Grid].Ring)))
        {
            var members = ring.ToList();
            var clockwise = WGPackGeometry.Clockwise(ring.Key.Role, ring.Key.Ring);
            var centre = Centre(ring.Key.Target);
            var bearings = members.Select(s => (float) (_transform.GetWorldPosition(s.Grid) - centre).ToAngle().Theta).ToList();
            var gaps = WGPackGeometry.Gaps(bearings, clockwise);
            for (var i = 0; i < members.Count; i++)
                Fly(pack, members[i], _members[members[i].Grid], clockwise, WGPackGeometry.Pace(gaps[i].Ahead, gaps[i].Behind, members.Count));
        }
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

    /// <summary>A ship's standing in a pack, made on its first tick in a fight; a pilot who took the helm over takes it up.</summary>
    private Member Enlist(Fighter ship, Pack pack)
    {
        if (!_members.TryGetValue(ship.Grid, out var member))
            _members[ship.Grid] = member = new Member { Role = Classify(ship.Grid), Name = Name(ship.Grid) };

        // A pilot who has handed the helm over gives up the pack's plan with it.
        if (member.Pilot != ship.Pilot)
            Unplan(member.Pilot);

        member.Pilot = ship.Pilot;
        member.Pack = pack.Id;
        return member;
    }

    /// <summary>
    /// The pack's target is the vessel most of its ships are on, the one it had before on a tie. Every pilot and
    /// gunner is told; the captain and the guns take it up only where their own rules let them fight it.
    /// </summary>
    private void Focus(Pack pack, List<Fighter> ships, TimeSpan now)
    {
        var focus = ships.GroupBy(s => s.Target)
            .OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key == pack.Focus).ThenBy(g => g.Key.Id)
            .First().Key;
        if (pack.Focus != focus)
        {
            var changed = pack.Focus != null;
            pack.Focus = focus;
            pack.Said.Clear();
            pack.HadEngines = false;
            pack.Crippled = false;
            if (changed && ships.Count > 1)
                Say(pack, Leader(ships).Grid, "focus", now, quiet: 30f);
        }

        foreach (var ship in ships)
            ship.Duty.FocusTarget = focus;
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

    /// <summary>Moves ships between holding their ring, running in and falling back.</summary>
    private void Stances(Pack pack, List<Fighter> ships, TimeSpan now)
    {
        Member? striker = null;
        foreach (var ship in ships)
        {
            var member = _members[ship.Grid];
            if (member.Stance != WGTacticStance.Ring && now >= member.Until)
            {
                if (member.Stance == WGTacticStance.Withdraw && ships.Count > 1)
                    Say(pack, ship.Grid, "back", now, quiet: 40f);
                member.Stance = WGTacticStance.Ring;
            }

            if (member.Stance == WGTacticStance.Run)
                striker = member;
        }

        // A ship with its shield down or its hull opened falls back while the others keep the target busy.
        foreach (var ship in ships)
        {
            var member = _members[ship.Grid];
            if (ships.Count < 2 || member.Stance == WGTacticStance.Withdraw || now < member.NextWithdraw || !Hurt(ship.Grid))
                continue;

            if (ships.Count(s => _members[s.Grid].Stance != WGTacticStance.Withdraw) < 2)
                break;

            if (striker == member)
                striker = null;
            member.Stance = WGTacticStance.Withdraw;
            member.Until = now + WithdrawLength;
            member.NextWithdraw = now + WithdrawRest;
            if (Say(pack, ship.Grid, "withdraw", now, quiet: 40f)
                && ships.FirstOrDefault(s => s.Grid != ship.Grid && _members[s.Grid].Stance != WGTacticStance.Withdraw) is { Grid.Valid: true } cover)
                Say(pack, cover.Grid, "cover", now, ally: ship.Grid, delay: 3f);
        }

        // One wolf at a time cuts in close, each in its turn.
        if (striker != null || now < pack.NextRun)
            return;

        var ready = ships.Where(s => _members[s.Grid] is { Role: WGTacticRole.Wolf, Stance: WGTacticStance.Ring }
                                     && _status.HullShare(s.Grid) >= RunHull).ToList();
        pack.NextRun = now + RunGap();
        if (ready.Count == 0)
            return;

        var next = ready[pack.Turn++ % ready.Count];
        var runner = _members[next.Grid];
        runner.Stance = WGTacticStance.Run;
        runner.Until = now + RunLength;
        if (ships.Count > 1)
            Say(pack, next.Grid, "run", now, quiet: 45f);
    }

    /// <summary>How long a pack waits between one run and the next.</summary>
    private TimeSpan RunGap() => TimeSpan.FromSeconds(_random.NextFloat(RunGapMin, RunGapMax));

    /// <summary>Whether a ship has reason to fall back: its shield is down and recharging, or its hull is opened.</summary>
    private bool Hurt(EntityUid grid)
    {
        if (_status.HullShare(grid) < WithdrawHull)
            return true;

        var shields = EntityQueryEnumerator<ShipShieldEmitterComponent, TransformComponent>();
        while (shields.MoveNext(out _, out var shield, out var xform))
        {
            if (xform.GridUid == grid && shield.Recharging)
                return true;
        }

        return false;
    }

    /// <summary>Sets a ship's orbit for its role, ring and stance.</summary>
    private void Fly(Pack pack, Fighter ship, Member member, bool clockwise, float pace)
    {
        var settings = ship.Duty.Navigation;
        // An order that asked for a wider orbit than the profile's, such as an admin's attack, sets the ring.
        var baseRadius = MathF.Max(MathF.Max(settings.AttackRange, ship.Duty.RequestedLoiterRadius), MinRadius);
        var radius = WGPackGeometry.Radius(member.Role, member.Stance, member.Ring, baseRadius, Reach(ship.Grid), pack.Crippled);
        var cruise = settings.AttackSpeed > 0f
            ? settings.AttackSpeed
            : CompOrNull<ShuttleComponent>(ship.Grid)?.BaseMaxLinearVelocity ?? 30f;
        var speed = member.Stance switch
        {
            WGTacticStance.Run => cruise * RunPace,
            WGTacticStance.Withdraw => cruise,
            _ when member.Role == WGTacticRole.Line => MathF.Max(cruise * LinePace * pace, LineSpeedMin),
            _ => cruise * pace,
        };

        // A speed of 0 would lift the limit altogether.
        _pilots.SetAttackPlan((ship.Pilot, ship.Duty), radius, MathF.Max(MathF.Round(speed), 1f), clockwise);
    }

    /// <summary>How far a ship's guns carry, from its gunners' own measure; 0 when nobody has measured.</summary>
    private float Reach(EntityUid grid) => _reach.GetValueOrDefault(grid);

    /// <summary>
    /// Gives every gunner of a fighting ship its pack's target, and its wolves' gunners the engines to aim for while
    /// the target has any and the crew is good enough to pick its shots; clears both from ships out of the fight.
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

            duty.Focus = focus;
            duty.AimPoint = member.Role == WGTacticRole.Wolf && WGCrewSkills.Effective(crew) >= WGCrewSkill.Regular
                ? EnginePoint(focus, now)
                : null;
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
            if (TerminatingOrDeleted(grid))
                _roles.Remove(grid);
        }

        // A ship that left a fight whole and was deleted later is forgotten here; a pooled test server never restarts the round.
        if (_roles.Count > 256)
        {
            foreach (var grid in _roles.Keys.ToArray())
            {
                if (TerminatingOrDeleted(grid))
                    _roles.Remove(grid);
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
