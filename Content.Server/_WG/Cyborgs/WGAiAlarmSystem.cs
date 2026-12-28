using System.Linq;
using Content.Server._NF.Station.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Managers;
using Content.Server.Power.Components;
using Content.Shared._ES.TileFires;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Rat.Overwatch;
using Content.Shared._WG.AiCoreCell;
using Content.Shared._WG.Cyborgs;
using Content.Shared._WG.NpcCrew;
using Content.Shared._WG.RMCCore.Stealth;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Invisibility;
using Content.Shared.APC;
using Content.Shared.Chat;
using Content.Shared.Eye;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Polymorph.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Tells an AI when its ship starts venting, catches fire, loses power or is boarded. Every few seconds it compares what
/// atmos and the APCs already know with the last time; nothing walks a grid. Each kind speaks at most once per
/// <see cref="Quiet"/>, adding up what happened in between.
/// </summary>
public sealed partial class WGAiAlarmSystem : EntitySystem
{
    /// <summary>The least time between two alarms of one kind.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(3);

    /// <summary>A stranger back within this long is still the same boarding.</summary>
    private static readonly TimeSpan StrangerMemory = TimeSpan.FromMinutes(1);

    private static readonly SoundSpecifier Chime = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");

    /// <summary>A hole or fire this near one already known is the same one, in tiles.</summary>
    private const int SameSpot = 8;

    /// <summary>Species that are kept as animals.</summary>
    private static readonly HashSet<ProtoId<SpeciesPrototype>> Animals = new() { "Monkey", "Kobold" };

    private const int MaxBurning = 64;
    private const int MaxAlarms = 8;

    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationAiVisionSystem _vision = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGAiSystemsMenuSystem _menu = default!;
    [Dependency] private WGCrewSecuritySystem _security = default!;
    [Dependency] private WGCrewSystem _crews = default!;
    [Dependency] private WGEncounterZoneSystem _standings = default!;
    [Dependency] private WGShipAccessSystem _access = default!;

    private TimeSpan _next;

    // Scratch, filled once a look for every ship with an AI awake.
    private readonly List<(EntityUid Ai, EntityUid Ship, ICommonSession Session)> _awake = new();
    private readonly Dictionary<EntityUid, List<EntityUid>> _deadApcs = new();
    private readonly Dictionary<EntityUid, List<EntityUid>> _people = new();
    private readonly Dictionary<EntityUid, List<EntityUid>> _shells = new();
    private readonly Dictionary<EntityUid, List<Vector2i>> _tileFires = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ESTileFireCreatedEvent>(OnTileFire);
    }

    /// <summary>Notes a burning floor tile on a ship with an AI awake, for the next look.</summary>
    private void OnTileFire(ref ESTileFireCreatedEvent args)
    {
        if (_transform.GetGrid(args.Coordinates) is not { } grid
            || !_tileFires.TryGetValue(grid, out var fires)
            || fires.Count >= MaxBurning
            || !TryComp<MapGridComponent>(grid, out var map))
            return;

        fires.Add(_map.LocalToTile(grid, map, args.Coordinates));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + LookInterval;
        Look();
    }

    /// <summary>Looks over every ship with an AI awake, as the timer does.</summary>
    public void Look()
    {
        FindAwake();
        if (_awake.Count == 0)
        {
            _tileFires.Clear();
            return;
        }

        Gather();
        foreach (var (ai, ship, session) in _awake)
        {
            var comp = EnsureComp<WGAiAlarmsComponent>(ai);
            if (comp.User != session.UserId || comp.Ship != ship)
                StartOver(comp, session, ship);

            LookForHoles(comp, ship);
            LookForFire(comp, ship);
            LookForPower(comp, ship);
            LookForBoarders(comp, ai, ship);
            comp.Primed = true;

            Speak((ai, comp), session);
        }

        foreach (var ship in _tileFires.Keys.ToArray())
        {
            if (_awake.TrueForAll(entry => entry.Ship != ship))
                _tileFires.Remove(ship);
            else
                _tileFires[ship].Clear();
        }
    }

    /// <summary>
    /// Every AI with a player, in its core or out driving a borg, and a working core on a grid. An AI without one keeps
    /// what it knew, so a core whose power blinks doesn't lose its alarms.
    /// </summary>
    private void FindAwake()
    {
        _awake.Clear();
        var query = EntityQueryEnumerator<StationAiHeldComponent, TransformComponent>();
        while (query.MoveNext(out var ai, out _, out var xform))
        {
            if (TryComp<ActorComponent>(_stationAi.WGBodyOf(ai), out var actor)
                && xform.GridUid is { } ship
                && _stationAi.TryGetCore(ai, out var core)
                && Transform(core.Owner).Anchored)
                _awake.Add((ai, ship, actor.PlayerSession));
        }
    }

    private static void StartOver(WGAiAlarmsComponent comp, ICommonSession session, EntityUid ship)
    {
        // Another ship keeps the player's mute; another player doesn't.
        if (comp.User is { } before && before != session.UserId)
            comp.Muted = false;

        comp.User = session.UserId;
        comp.Ship = ship;
        comp.Primed = false;
        comp.Venting.Clear();
        comp.Burning.Clear();
        comp.DeadApcs.Clear();
        comp.Strangers.Clear();
        comp.Crew.Clear();
        comp.Cyborgs.Clear();
        comp.Waiting.Clear();
        comp.Alarms.Clear();
    }

    /// <summary>Sorts the APCs without power and the people aboard by ship, in one pass for all of them.</summary>
    private void Gather()
    {
        _deadApcs.Clear();
        _people.Clear();
        _shells.Clear();
        foreach (var (_, ship, _) in _awake)
        {
            _deadApcs.TryAdd(ship, new List<EntityUid>());
            _people.TryAdd(ship, new List<EntityUid>());
            _shells.TryAdd(ship, new List<EntityUid>());
            _tileFires.TryAdd(ship, new List<Vector2i>());
        }

        var apcs = EntityQueryEnumerator<ApcComponent, TransformComponent>();
        while (apcs.MoveNext(out var uid, out var apc, out var xform))
        {
            if (xform.GridUid is { } grid && _deadApcs.TryGetValue(grid, out var dead)
                && apc.MainBreakerEnabled && apc.LastExternalState == ApcExternalPowerState.None)
                dead.Add(uid);
        }

        var people = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (people.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is not { } grid || !_people.TryGetValue(grid, out var aboard))
                continue;

            if (HasComp<BorgChassisComponent>(uid) && CompOrNull<MindContainerComponent>(uid)?.HasMind != true)
                _shells[grid].Add(uid);
            else if (CanBoard(uid) && _security.IsBoardingCandidate(uid))
                aboard.Add(uid);
        }
    }

    /// <summary>Whether a mob is a person, a cyborg, a xenonid or a borer, rather than an animal or a pet.</summary>
    private bool CanBoard(EntityUid uid)
    {
        if (TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
            return !Animals.Contains(humanoid.Species);

        return HasComp<BorgChassisComponent>(uid) || HasComp<XenoComponent>(uid) || _security.IsAlwaysHostile(uid);
    }

    private void LookForHoles(WGAiAlarmsComponent comp, EntityUid ship)
    {
        var holes = new List<Vector2i>();
        _atmos.WGVentingHoles(ship, holes);
        Compare(comp, ship, WGAiAlarmKind.Breach, comp.Venting, holes);
        comp.Venting = holes;
    }

    private void LookForFire(WGAiAlarmsComponent comp, EntityUid ship)
    {
        var fires = new List<Vector2i>(_tileFires[ship]);
        _atmos.WGBurningTiles(ship, fires, MaxBurning);

        // Past the limit which tiles are listed is chance, so only the first flames count as news.
        if (fires.Count < MaxBurning || comp.Burning.Count == 0)
            Compare(comp, ship, WGAiAlarmKind.Fire, comp.Burning, fires);
        comp.Burning = fires;
    }

    /// <summary>Raises one alarm for each spot that is near none known before, nor near another new one.</summary>
    private void Compare(WGAiAlarmsComponent comp, EntityUid ship, WGAiAlarmKind kind, List<Vector2i> known, List<Vector2i> found)
    {
        if (!comp.Primed || found.Count == 0 || !TryComp<MapGridComponent>(ship, out var grid))
            return;

        var fresh = new List<Vector2i>();
        foreach (var tile in found)
        {
            if (Near(known, tile) || Near(fresh, tile))
                continue;

            fresh.Add(tile);
            Raise(comp, kind, _map.GridTileToLocal(ship, grid, tile));
        }
    }

    private static bool Near(List<Vector2i> tiles, Vector2i tile)
    {
        foreach (var other in tiles)
        {
            if ((other - tile).LengthSquared <= SameSpot * SameSpot)
                return true;
        }

        return false;
    }

    private void LookForPower(WGAiAlarmsComponent comp, EntityUid ship)
    {
        var dead = _deadApcs[ship];
        if (comp.Primed)
        {
            foreach (var apc in dead)
            {
                if (!comp.DeadApcs.Contains(apc))
                    Raise(comp, WGAiAlarmKind.Power, Transform(apc).Coordinates);
            }
        }

        comp.DeadApcs.Clear();
        comp.DeadApcs.UnionWith(dead);
    }

    /// <summary>
    /// A boarding is a stranger (<see cref="IsStranger"/>) who comes aboard and isn't known from before
    /// (<see cref="IsKnown"/>). One who is hidden (<see cref="IsHidden"/>) raises nothing until they show themselves. Their
    /// place is given only once a camera shows them, and who they are never is.
    /// </summary>
    private void LookForBoarders(WGAiAlarmsComponent comp, EntityUid ai, EntityUid ship)
    {
        var now = _timing.CurTime;
        foreach (var shell in _shells[ship])
        {
            // A stranger's cyborg isn't the crew's because its player left it.
            if (!comp.Strangers.ContainsKey(shell))
                comp.Cyborgs.Add(shell);
        }

        foreach (var person in _people[ship])
        {
            if (!comp.Primed && HasComp<BorgChassisComponent>(person))
                comp.Cyborgs.Add(person);

            if (!IsStranger(ai, ship, person))
            {
                if (CrewKey(person) is { } key)
                    comp.Crew[key] = (person, now);
                comp.Strangers.Remove(person);
                continue;
            }

            if (IsKnown(comp, ai, ship, person))
            {
                comp.Strangers.Remove(person);
                continue;
            }

            var known = comp.Strangers.TryGetValue(person, out var stranger);
            if (!known && comp.Primed && IsHidden(person))
                continue;

            stranger ??= comp.Strangers[person] = new WGAiAlarmsComponent.Stranger { Shown = !comp.Primed };
            stranger.LastAboard = now;
            if (!comp.Primed)
                continue;

            var shown = !stranger.Shown && Sees(ship, person);
            if (!known || shown)
                Raise(comp, WGAiAlarmKind.Boarding, shown ? Tile(ship, person) : null, known ? 0 : 1);

            stranger.Shown |= shown;
        }

        foreach (var (person, stranger) in comp.Strangers.ToArray())
        {
            if (now - stranger.LastAboard > StrangerMemory)
                comp.Strangers.Remove(person);
        }
    }

    /// <summary>
    /// Whether someone who passes for a stranger is still no boarder: the AI's own cyborg or one of the crew's, a crew
    /// member in a new body, or one still aboard who put their card away.
    /// </summary>
    private bool IsKnown(WGAiAlarmsComponent comp, EntityUid ai, EntityUid ship, EntityUid person)
    {
        if (_security.IsAlwaysHostile(person) || IsStation(ship))
            return false;

        if (comp.Cyborgs.Contains(person)
            || CompOrNull<StationAiHeldComponent>(ai)?.CurrentConnectedEntity == person
            || CompOrNull<WGAiRemoteLinkComponent>(person)?.Ai == ai)
            return true;

        if (CrewKey(person) is not { } key || !comp.Crew.TryGetValue(key, out var crew))
            return false;

        if (crew.Body != person)
            return true;

        // Someone taken off the ship's list is a stranger once they have been away.
        if (_timing.CurTime - crew.LastAboard > StrangerMemory)
            return false;

        comp.Crew[key] = (person, _timing.CurTime);
        return true;
    }

    private (NetUserId User, string Name)? CrewKey(EntityUid person)
    {
        return CompOrNull<ActorComponent>(person)?.PlayerSession.UserId is { } user ? (user, Name(person)) : null;
    }

    /// <summary>
    /// Whether someone has no business aboard. On a ship: not its owner, on its access list, in its linked crew or
    /// company, trusted by its command, of its faction or the AI's, or one of its NPC crew. On a station, which anyone may visit: only someone of
    /// a company at war with it, and a cortical borer.
    /// </summary>
    public bool IsStranger(EntityUid ai, EntityUid ship, EntityUid person)
    {
        if (_security.IsAlwaysHostile(person))
            return true;

        var theirs = Company(person);
        var ours = Company(ship);
        if (IsStation(ship))
            return _standings.AtWar(ours, theirs);

        if (WGCompanyFamily.Same(ours, theirs) || WGCompanyFamily.Same(Company(ai), theirs) || _crews.HomeShip(person) == ship)
            return false;

        if (_access.CanManage(person, ship))
            return false;

        return !TryComp<WGShipAccessComponent>(ship, out var access)
            || !_access.TryGetCard(person, out var card)
            || !_access.TryGetKey(card, out var key)
            || !_access.TryGetEntry(access, key, out _) && !access.CrewKeys.Contains(key) && !access.CompanyKeys.Contains(key);
    }

    /// <summary>A faction's company id, or empty for none.</summary>
    private string Company(EntityUid uid)
    {
        return WGCompanyFamily.Of(CompOrNull<CompanyComponent>(uid)?.CompanyName.Id);
    }

    /// <summary>Whether a grid is part of a station rather than a ship, as the drydock tells them apart.</summary>
    private bool IsStation(EntityUid grid)
    {
        return TryComp<StationMemberComponent>(grid, out var member)
            && !HasComp<ShuttleDeedComponent>(grid)
            && !HasComp<ExtraShuttleInformationComponent>(member.Station);
    }

    /// <summary>Whether a camera shows someone: it covers their tile, and they aren't hidden.</summary>
    private bool Sees(EntityUid ship, EntityUid person)
    {
        return !IsHidden(person)
            && TryComp<BroadphaseComponent>(ship, out var broadphase)
            && TryComp<MapGridComponent>(ship, out var grid)
            && _vision.IsAccessible((ship, broadphase, grid), _map.LocalToTile(ship, grid, Transform(person).Coordinates));
    }

    /// <summary>Whether someone is inside something, cloaked, out of phase or disguised as an object.</summary>
    public bool IsHidden(EntityUid person)
    {
        return _containers.IsEntityInContainer(person)
            || TryComp<StealthComponent>(person, out var stealth) && stealth.Enabled
                && _stealth.GetVisibility(person, stealth) < stealth.ExamineThreshold
            || TryComp<VisibilityComponent>(person, out var visibility) && (visibility.Layer & (int) VisibilityFlags.Normal) == 0
            || HasComp<EntityActiveInvisibleComponent>(person)
            || HasComp<XenoActiveInvisibleComponent>(person)
            || HasComp<ChameleonDisguisedComponent>(person);
    }

    /// <summary>The tile someone stands on, so the alarm doesn't follow them.</summary>
    private EntityCoordinates? Tile(EntityUid ship, EntityUid person)
    {
        return TryComp<MapGridComponent>(ship, out var grid)
            ? _map.GridTileToLocal(ship, grid, _map.LocalToTile(ship, grid, Transform(person).Coordinates))
            : null;
    }

    private static void Raise(WGAiAlarmsComponent comp, WGAiAlarmKind kind, EntityCoordinates? at, int count = 1)
    {
        if (!comp.Waiting.TryGetValue(kind, out var waiting))
            comp.Waiting[kind] = waiting = new WGAiAlarmsComponent.Pending();

        waiting.Count += count;
        waiting.At = at ?? waiting.At;
    }

    /// <summary>Gives out what waits, one alarm a kind, for the kinds whose quiet time is over.</summary>
    private void Speak(Entity<WGAiAlarmsComponent> ai, ICommonSession session)
    {
        var now = _timing.CurTime;
        var spoke = false;
        foreach (var (kind, waiting) in ai.Comp.Waiting)
        {
            if (waiting.Count == 0 && waiting.At == null || now < waiting.Next)
                continue;

            Give(ai, session, kind, waiting.Count, waiting.At);
            waiting.Count = 0;
            waiting.At = null;
            waiting.Next = now + Quiet;
            spoke = true;
        }

        if (spoke)
            Ring(ai, session);
    }

    /// <summary>Puts an alarm on the board, and in the chat unless it is muted.</summary>
    private void Give(Entity<WGAiAlarmsComponent> ai, ICommonSession session, WGAiAlarmKind kind, int count, EntityCoordinates? at)
    {
        var alarm = new WGAiAlarmsComponent.Alarm(ai.Comp.NextId++, kind, count, at, _timing.CurTime);
        ai.Comp.Alarms.Insert(0, alarm);
        if (ai.Comp.Alarms.Count > MaxAlarms)
            ai.Comp.Alarms.RemoveAt(MaxAlarms);

        if (ai.Comp.Muted)
            return;

        var message = Loc.GetString(Line(alarm), ("count", alarm.Count));
        var wrapped = Loc.GetString("chat-manager-server-wrap-message", ("message", FormattedMessage.EscapeText(message)));
        _chat.ChatMessageToOne(ChatChannel.Server, message, wrapped, default, false, session.Channel, colorOverride: Color.Orange);
    }

    /// <summary>Chimes for what was just given, and shows it in the menu if that is open.</summary>
    private void Ring(Entity<WGAiAlarmsComponent> ai, ICommonSession session)
    {
        if (!ai.Comp.Muted)
            _audio.PlayGlobal(Chime, session);
        if (_ui.IsUiOpen(ai.Owner, WGAiSystemsUiKey.Key, ai))
            _menu.UpdateAlarms(ai);
    }

    /// <summary>
    /// Raises an alarm nothing on the ship is behind. It has no place, says one of whatever it is, and doesn't wait for the
    /// quiet time. What is really wrong and waits its turn is left as it is. False for an AI that has no board yet, or sleeps.
    /// </summary>
    public bool WGFalseAlarm(EntityUid ai, WGAiAlarmKind kind, ICommonSession session)
    {
        if (HasComp<WGAiAsleepComponent>(ai) || !TryComp<WGAiAlarmsComponent>(ai, out var comp))
            return false;

        Give((ai, comp), session, kind, 1, null);
        Ring((ai, comp), session);
        return true;
    }

    private static string Line(WGAiAlarmsComponent.Alarm alarm)
    {
        return alarm.Kind switch
        {
            WGAiAlarmKind.Breach => "wg-ai-alarm-breach",
            WGAiAlarmKind.Fire => "wg-ai-alarm-fire",
            WGAiAlarmKind.Power => "wg-ai-alarm-power",
            _ when alarm.Count == 0 => "wg-ai-alarm-boarding-shown",
            _ when alarm.At != null => "wg-ai-alarm-boarding",
            _ => "wg-ai-alarm-boarding-unseen",
        };
    }

    /// <summary>Puts an AI's alarms and its mute into the menu's state.</summary>
    public void Fill(EntityUid ai, WGAiSystemsState state)
    {
        if (!TryComp<WGAiAlarmsComponent>(ai, out var comp))
            return;

        state.Muted = comp.Muted;
        foreach (var alarm in comp.Alarms)
        {
            state.Alarms.Add(new WGAiAlarmEntry(alarm.Id, alarm.Kind, alarm.Count, alarm.At != null, alarm.Time));
        }
    }

    public void SetMuted(EntityUid ai, bool muted)
    {
        EnsureComp<WGAiAlarmsComponent>(ai).Muted = muted;
    }

    /// <summary>Moves an AI's view to its latest alarm that has a place.</summary>
    public bool ViewLatest(EntityUid ai)
    {
        return TryComp<WGAiAlarmsComponent>(ai, out var comp)
            && comp.Alarms.Find(alarm => alarm.At != null) is { } latest
            && View(ai, latest.Id);
    }

    /// <summary>What to tell an AI whose view couldn't be moved to an alarm.</summary>
    public LocId WhyNoView(EntityUid ai)
    {
        if (_stationAi.TryGetCore(ai, out var core) && core.Comp is { Remote: false })
            return "wg-ai-alarm-no-view-holopad";

        return CompOrNull<WGAiAlarmsComponent>(ai)?.Alarms.Exists(alarm => alarm.At != null) == true
            ? "wg-ai-alarm-no-view-now"
            : "wg-ai-alarm-no-view-unplaced";
    }

    /// <summary>Moves an AI's view to one of its alarms. False if it has no place, or the AI isn't looking around.</summary>
    public bool View(EntityUid ai, int id)
    {
        if (!TryComp<WGAiAlarmsComponent>(ai, out var comp)
            || comp.Alarms.Find(alarm => alarm.Id == id) is not { At: { } at }
            || at.EntityId != Transform(ai).GridUid
            || !_stationAi.TryGetCore(ai, out var core)
            || core.Comp is not { Remote: true, RemoteEntity: { } eye }
            || TerminatingOrDeleted(eye))
            return false;

        // A body camera feed would keep the view where it is.
        RemComp<RatOverwatchWatchingComponent>(ai);
        _transform.SetCoordinates(eye, at);
        return true;
    }
}
