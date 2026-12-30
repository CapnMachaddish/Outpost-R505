using Content.Server._WG.LazyParts;
using Content.Server._WG.NpcCrew.Components;
using Content.Server.Chat.Systems;
using Content.Shared._WG.LazyParts;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Chat;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// How an NPC crew takes a visitor's conduct aboard its ship. A player seen with a gun in hand is told to put it away
/// and has <see cref="BrandishTime"/> to do it before the crew turn on it; a player seen by one of its fighters picking
/// up something of the ship's is a thief and is fought at once. Crews already hostile to strangers are left to that,
/// and anyone the ship's command forgives or welcomes where it stands may carry a gun aboard. Who sees whom comes from
/// the crew's security scan (<see cref="WGCrewSecuritySystem"/>), one pass over guards and visitors for both.
/// </summary>
public sealed partial class WGCrewConductSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGCrewAlertSystem _alerts = default!;
    [Dependency] private WGCrewSecuritySystem _security = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;

    /// <summary>How long a player told to put its gun away has to do it.</summary>
    public static readonly TimeSpan BrandishTime = TimeSpan.FromSeconds(10);

    /// <summary>How often hauling is checked.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    private TimeSpan _next;
    [Dependency] private Robust.Shared.Random.IRobustRandom _random = default!;
    private readonly Stack<EntityUid> _hullWalk = new();

    /// <summary>Players told to put a gun away, by ship and crew: when their time runs out, and whether it has.</summary>
    private readonly Dictionary<(EntityUid Grid, string Group, EntityUid Player), (TimeSpan Deadline, bool Turned)> _warned = new();

    private readonly HashSet<(EntityUid Grid, string Group, EntityUid Player)> _armed = new();
    private readonly Dictionary<(EntityUid Grid, string Group, EntityUid Player), EntityUid> _seen = new();

    /// <summary>Whether each player met this sweep holds a gun.</summary>
    private readonly Dictionary<EntityUid, bool> _guns = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewPropertyComponent, GotEquippedHandEvent>(OnPickedUp);
        SubscribeLocalEvent<WGCrewPropertyComponent, WGPartMadeEvent>(OnPartMade);
        _next = _timing.CurTime + TimeSpan.FromSeconds(0.5 * _random.NextFloat()); // random phase so the 1 Hz crew sweeps don't share a tick
    }

    /// <summary>Marks every item aboard a ship, stowed or carried, as its crew's property.</summary>
    public void MarkProperty(EntityUid grid, string group)
    {
        // Walks the hull's descendants, containers included, rather than every item in the world.
        _hullWalk.Clear();
        _hullWalk.Push(grid);
        while (_hullWalk.Count > 0)
        {
            var parent = _hullWalk.Pop();
            var children = Transform(parent).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                _hullWalk.Push(child);
                // A machine or door whose parts were never made carries the mark for them.
                if (!HasComp<ItemComponent>(child) && !HasComp<WGUnmadePartsComponent>(child) && !HasComp<WGUnmadeBoardComponent>(child))
                    continue;

                var property = EnsureComp<WGCrewPropertyComponent>(child);
                property.Grid = grid;
                property.Group = group;
            }
        }
    }

    /// <summary>A part made later in something of the crew's is as much theirs.</summary>
    private void OnPartMade(Entity<WGCrewPropertyComponent> ent, ref WGPartMadeEvent args)
    {
        if (!HasComp<ItemComponent>(args.Part))
            return;

        var property = EnsureComp<WGCrewPropertyComponent>(args.Part);
        property.Grid = ent.Comp.Grid;
        property.Group = ent.Comp.Group;
    }

    /// <summary>Whether a player has been told to put its gun away aboard a crew's ship.</summary>
    public bool IsWarned(EntityUid grid, string group, EntityUid player) => _warned.ContainsKey((grid, group, player));

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Interval;
        UpdateHauling(now);
    }

    /// <summary>Starts a sweep of the guards' visitors; the crew's security scan runs it once a second.</summary>
    public void BeginSweep()
    {
        _armed.Clear();
        _seen.Clear();
        _guns.Clear();
    }

    /// <summary>
    /// Whether a guard minds this visitor's conduct: a player holding a gun, not its own crew, that its crew minds
    /// (<see cref="Minds"/>) and its ship's command doesn't let carry one.
    /// </summary>
    public bool Watches(EntityUid guard, WGCrewComponent member, WGCrewSecurityComponent rules, EntityUid grid, EntityUid visitor)
    {
        if (!HasComp<ActorComponent>(visitor))
            return false;

        if (!_guns.TryGetValue(visitor, out var armed))
            _guns[visitor] = armed = HoldsGun(visitor);

        return armed && !_crew.SameCrew(guard, visitor) && Minds(grid, member.Group, rules, visitor)
               && !Commanded(guard, visitor);
    }

    /// <summary>Notes an armed visitor a guard watches, and whether it sees it.</summary>
    public void Note(EntityUid guard, EntityUid grid, string group, EntityUid visitor, bool seen)
    {
        var key = (grid, group, visitor);
        _armed.Add(key);
        if (seen)
            _seen.TryAdd(key, guard);
    }

    /// <summary>Ends a sweep: warns whoever was newly seen armed, notes who complied and turns on who did not in time.</summary>
    public void EndSweep()
    {
        var now = _timing.CurTime;
        foreach (var (key, speaker) in _seen)
        {
            if (_warned.ContainsKey(key))
                continue;

            _warned[key] = (now + BrandishTime, false);
            Say(speaker, "wg-crew-conduct-brandish-warn");
        }

        foreach (var key in new List<(EntityUid Grid, string Group, EntityUid Player)>(_warned.Keys))
        {
            var warning = _warned[key];
            if (warning.Turned)
            {
                // A player they turned on stays their enemy until it leaves the ship.
                if (TerminatingOrDeleted(key.Player) || Transform(key.Player).GridUid != key.Grid)
                    _warned.Remove(key);
                continue;
            }

            if (!_armed.Contains(key))
            {
                // Put away while still in sight: the crew say so. One the ship's command now lets be just goes unremarked.
                if (!TerminatingOrDeleted(key.Player) && Transform(key.Player).GridUid == key.Grid && !HoldsGun(key.Player)
                    && Seer(key) is { } seer)
                    Say(seer, "wg-crew-conduct-brandish-complied");
                _warned.Remove(key);
                continue;
            }

            if (now < warning.Deadline || !_seen.TryGetValue(key, out var speaker))
                continue;

            _warned[key] = (warning.Deadline, true);
            Say(speaker, "wg-crew-conduct-brandish-hostile");
            _crew.AnswerAttack(key.Grid, key.Group, key.Player);
            Log.Debug($"{ToPrettyString(key.Player)} kept a gun out aboard {ToPrettyString(key.Grid)}; crew {key.Group} turned hostile.");
        }
    }

    /// <summary>A stranger seen by one of the crew's fighters picking up the ship's property is fought at once, unless the ship forgives it.</summary>
    private void OnPickedUp(Entity<WGCrewPropertyComponent> ent, ref GotEquippedHandEvent args)
    {
        var thief = args.User;
        var grid = ent.Comp.Grid;
        if (!HasComp<ActorComponent>(thief) || Transform(thief).GridUid != grid || TerminatingOrDeleted(grid))
            return;

        var crew = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (crew.MoveNext(out var uid, out var member, out var xform))
        {
            if (member.Group != ent.Comp.Group || xform.GridUid != grid || !_crew.IsFighter(uid, member)
                || !_mobs.IsAlive(uid) || HasComp<ActorComponent>(uid) || _crew.SameCrew(uid, thief)
                || _crew.Forgives(uid, thief) || !_weapons.CanSee(uid, thief, ignoreStealth: true))
                continue;

            Say(uid, "wg-crew-conduct-theft");
            _crew.AnswerAttack(grid, member.Group, thief);
            Log.Debug($"{ToPrettyString(thief)} was seen taking {ToPrettyString(ent)} aboard {ToPrettyString(grid)}; crew {member.Group} turned hostile.");
            return;
        }
    }

    /// <summary>
    /// Whether the crew mind a player's gun: not when they already fight every stranger or are in a fight of their own,
    /// unless they have already told it.
    /// </summary>
    private bool Minds(EntityUid grid, string group, WGCrewSecurityComponent rules, EntityUid player)
    {
        return _warned.ContainsKey((grid, group, player))
               || rules.Boarding != WGCrewSecurityResponse.Hostile && !_alerts.IsAlerted(grid, group);
    }

    /// <summary>
    /// Whether the ship's command lets a player carry a gun past this crewman: one it forgives, or welcomes where it
    /// stands. Only a commanding system answers, so a ship without one keeps the rule for everyone.
    /// </summary>
    private bool Commanded(EntityUid crew, EntityUid player)
    {
        return _crew.Forgives(crew, player) || _security.CommandAuthorizes(crew, player);
    }

    private bool HoldsGun(EntityUid player)
    {
        foreach (var held in _hands.EnumerateHeld(player))
        {
            if (HasComp<GunComponent>(held))
                return true;
        }

        return false;
    }

    /// <summary>A living crewman of the ship who can see the player.</summary>
    private EntityUid? Seer((EntityUid Grid, string Group, EntityUid Player) key)
    {
        var crew = EntityQueryEnumerator<WGCrewComponent, TransformComponent>();
        while (crew.MoveNext(out var uid, out var member, out var xform))
        {
            if (member.Group == key.Group && xform.GridUid == key.Grid && _mobs.IsAlive(uid)
                && !HasComp<ActorComponent>(uid) && _weapons.CanSee(uid, key.Player))
                return uid;
        }

        return null;
    }

    private void Say(EntityUid uid, string line)
    {
        _chat.TrySendInGameICMessage(uid, Loc.GetString(line), InGameICChatType.Speak, hideChat: false,
            checkRadioPrefix: false);
    }
}
