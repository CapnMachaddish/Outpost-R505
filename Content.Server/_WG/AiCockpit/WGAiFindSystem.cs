using System.Linq;
using System.Numerics;
using Content.Server._WG.AiSight;
using Content.Server._WG.Cyborgs;
using Content.Shared._Rat.Overwatch;
using Content.Shared._WG.AiCockpit;
using Content.Shared._WG.AiCoreCell;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Silicons.StationAi;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.AiCockpit;

/// <summary>
/// An AI searches its ship by name: rooms on its plan, machines that report to it, and people while a camera shows them.
/// Picking one moves its view there.
/// </summary>
public sealed partial class WGAiFindSystem : EntitySystem
{
    /// <summary>The longest text searched for, and the most results.</summary>
    private const int MaxText = 40;
    private const int MaxFound = 30;

    private static readonly TimeSpan SearchInterval = TimeSpan.FromSeconds(0.5);

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WGAiAlarmSystem _alarms = default!;
    [Dependency] private WGAiSightSystem _sight = default!;

    private readonly Dictionary<EntityUid, Search> _searches = new();

    private sealed class Search
    {
        public TimeSpan Next;
        public string Text = string.Empty;
        public List<Place> Places = new();

        /// <summary>By row, which of its machines the next click goes to.</summary>
        public readonly Dictionary<int, int> Turns = new();
    }

    /// <summary>
    /// Something found, and where on the ship it was then. Anything but a room is looked for again when it is picked. Machines of
    /// one name by one room are one row, led by the nearest of them, and All lists them nearest first.
    /// </summary>
    public readonly record struct Place(
        WGAiFoundKind Kind, string Name, EntityUid? Target, Vector2 At, string? Near = null, float Distance = 0f, int Count = 1,
        IReadOnlyList<EntityUid>? All = null);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StationAiHeldComponent, WGAiFindActionEvent>(OnAction);
        SubscribeLocalEvent<WGAiAsleepComponent, ComponentStartup>(OnAsleep);
        Subs.BuiEvents<StationAiHeldComponent>(WGAiFindUiKey.Key, subs =>
        {
            subs.Event<WGAiFindMessage>(OnFind);
            subs.Event<WGAiGoToMessage>(OnGoTo);
            subs.Event<BoundUIClosedEvent>(OnClosed);
        });
    }

    private void OnAction(Entity<StationAiHeldComponent> ent, ref WGAiFindActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (Refuse(ent))
            return;

        if (!_ui.TryToggleUi(ent.Owner, WGAiFindUiKey.Key, ent.Owner))
            return;

        _ui.SetUiState(ent.Owner, WGAiFindUiKey.Key, new WGAiFindState(string.Empty, new List<WGAiFound>()));
    }

    /// <summary>Tells an AI why it can't search now. False if it can.</summary>
    private bool Refuse(EntityUid ai)
    {
        if (WhyNot(ai) is not { } reason)
            return false;

        _popup.PopupCursor(Loc.GetString(reason), ai, PopupType.MediumCaution);
        return true;
    }

    /// <summary>Why an AI can't search its ship now, or null if it can. On a holopad it has no view to move.</summary>
    public LocId? WhyNot(EntityUid ai)
    {
        if (!_cfg.GetCVar(AiCockpitCVars.Find))
            return "wg-ai-find-off";

        if (_stationAi.WGLooksFromCore(ai))
            return "wg-ai-find-no-ship";

        if (_stationAi.TryGetCore(ai, out var core) && core.Comp is { Remote: false })
            return "wg-ai-alarm-no-view-holopad";

        return null;
    }

    /// <summary>An AI that falls asleep has nothing left to search.</summary>
    private void OnAsleep(Entity<WGAiAsleepComponent> ent, ref ComponentStartup args)
    {
        _ui.CloseUi(ent.Owner, WGAiFindUiKey.Key);
    }

    private void OnClosed(Entity<StationAiHeldComponent> ent, ref BoundUIClosedEvent args)
    {
        _searches.Remove(ent);
    }

    private void OnFind(Entity<StationAiHeldComponent> ent, ref WGAiFindMessage args)
    {
        if (args.Actor != ent.Owner || Refuse(ent))
            return;

        if (_searches.TryGetValue(ent, out var search) && _timing.CurTime < search.Next)
            return;

        SearchFor(ent, args.Text);
    }

    /// <summary>Searches an AI's ship and shows its player what was found, for <see cref="Pick"/>.</summary>
    public IReadOnlyList<Place> SearchFor(EntityUid ai, string text)
    {
        text = text.Trim();
        if (text.Length > MaxText)
            text = text[..MaxText];

        var search = new Search
        {
            Next = _timing.CurTime + SearchInterval,
            Text = text,
            Places = text.Length == 0 ? new List<Place>() : Find(ai, text),
        };
        _searches[ai] = search;
        Show(ai, search);
        return search.Places;
    }

    private void Show(EntityUid ai, Search search)
    {
        _ui.SetUiState(ai, WGAiFindUiKey.Key,
            new WGAiFindState(search.Text, search.Places.Select(place =>
                new WGAiFound(place.Kind, place.Name, place.Near, (int) MathF.Round(place.Distance), place.Count)).ToList()));
    }

    /// <summary>
    /// Moves an AI's view to a row of its last search. Each time the same row is picked, the next of its machines is meant. The rows
    /// keep their order, so a second click hits the same one, and get their distances anew.
    /// </summary>
    public bool Pick(EntityUid ai, int index)
    {
        if (!_searches.TryGetValue(ai, out var search) || index < 0 || index >= search.Places.Count)
            return false;

        var place = search.Places[index];
        if (place.All is not { Count: > 1 } all)
        {
            if (!GoTo(ai, place))
                return false;
        }
        else
        {
            // One that is gone or doesn't report any more is passed over.
            var turn = search.Turns.GetValueOrDefault(index);
            var tried = 0;
            while (tried < all.Count && !GoTo(ai, place with { Target = all[(turn + tried) % all.Count] }))
            {
                tried++;
            }

            if (tried == all.Count)
                return false;

            search.Turns[index] = (turn + tried + 1) % all.Count;
        }

        Measure(ai, search);
        Show(ai, search);
        return true;
    }

    /// <summary>Works out how far each row is from where an AI looks now.</summary>
    private void Measure(EntityUid ai, Search search)
    {
        if (Transform(ai).GridUid is not { } ship || !TryGetEye(ai, out var eye))
            return;

        var toShip = _transform.GetInvWorldMatrix(ship);
        var view = PlaceOf(eye);
        for (var i = 0; i < search.Places.Count; i++)
        {
            var place = search.Places[i];
            var least = float.MaxValue;
            foreach (var uid in place.All ?? Array.Empty<EntityUid>())
            {
                // Somebody out of sight stays where they were found, as their distance would give them away.
                if (!TerminatingOrDeleted(uid)
                    && Transform(uid).GridUid == ship
                    && (place.Kind != WGAiFoundKind.Person || IsShown(ai, uid)))
                    least = MathF.Min(least, Vector2.Distance(PlaceOf(uid), view));
            }

            if (least.Equals(float.MaxValue))
                least = Vector2.Distance(place.At, view);
            search.Places[i] = place with { Distance = least };
        }

        Vector2 PlaceOf(EntityUid uid) => Vector2.Transform(_transform.GetWorldPosition(uid), toShip);
    }

    private void OnGoTo(Entity<StationAiHeldComponent> ent, ref WGAiGoToMessage args)
    {
        if (args.Actor != ent.Owner
            || Refuse(ent)
            || !_searches.TryGetValue(ent, out var search)
            || args.Index < 0
            || args.Index >= search.Places.Count)
            return;

        if (!Pick(ent, args.Index))
            _popup.PopupCursor(Loc.GetString("wg-ai-find-gone"), ent, PopupType.MediumCaution);
    }

    /// <summary>What on an AI's ship goes by a text: rooms first, then people a camera shows, then machines, each nearest first.</summary>
    public List<Place> Find(EntityUid ai, string text)
    {
        var found = new List<Place>();
        if (_stationAi.WGLooksFromCore(ai) || Transform(ai).GridUid is not { } ship || !TryGetEye(ai, out var eye))
            return found;

        var toShip = _transform.GetInvWorldMatrix(ship);

        // Watching a body camera, the AI looks from its wearer, and its own eye waits where it was.
        var view = PositionOf(TryComp<EyeComponent>(ai, out var look)
            && look.Target is { } seen
            && !TerminatingOrDeleted(seen)
            && Transform(seen).MapID == Transform(ship).MapID
                ? seen
                : eye);
        var plan = CompOrNull<NavMapComponent>(ship);
        if (plan != null)
        {
            foreach (var beacon in plan.Beacons.Values)
            {
                if (Matches(beacon.Text, text))
                    found.Add(new Place(WGAiFoundKind.Room, beacon.Text, null, beacon.Position, null, Vector2.Distance(beacon.Position, view)));
            }
        }

        // The name comes first, as asking the cameras costs more.
        var people = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (people.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ship || uid == ai)
                continue;

            var name = Identity.Name(uid, EntityManager, ai);
            if (Matches(name, text) && IsShown(ai, uid))
                Add(WGAiFoundKind.Person, name, uid);
        }

        foreach (var (uid, kind) in _sight.Reporting(ship))
        {
            var name = Name(uid);
            if (Matches(name, text) || Matches(Loc.GetString($"wg-ai-find-words-{kind.ToString().ToLowerInvariant()}"), text))
                Add(WGAiFoundKind.Machine, name, uid);
        }

        // People stay apart, as two can go by one name.
        return found
            .OrderBy(place => place.Distance)
            .GroupBy(place => (place.Kind, place.Name, place.Near, Alone: place.Kind == WGAiFoundKind.Machine ? null : (object) place))
            .Select(same => same.First() with
            {
                Count = same.Count(),
                All = same.Where(place => place.Target != null).Select(place => place.Target!.Value).ToList(),
            })
            .OrderBy(place => place.Kind)
            .ThenBy(place => place.Distance)
            .Take(MaxFound)
            .ToList();

        Vector2 PositionOf(EntityUid uid) => Vector2.Transform(_transform.GetWorldPosition(uid), toShip);

        void Add(WGAiFoundKind kind, string name, EntityUid uid)
        {
            var at = PositionOf(uid);
            found.Add(new Place(kind, name, uid, at, NearestRoom(plan, at), Vector2.Distance(at, view)));
        }
    }

    /// <summary>The name on a ship's plan nearest to a spot on it, or null if it has none.</summary>
    private static string? NearestRoom(NavMapComponent? plan, Vector2 at)
    {
        string? nearest = null;
        var best = float.MaxValue;
        if (plan == null)
            return null;

        foreach (var beacon in plan.Beacons.Values)
        {
            var distance = Vector2.DistanceSquared(beacon.Position, at);
            if (distance >= best || string.IsNullOrWhiteSpace(beacon.Text))
                continue;

            best = distance;
            nearest = beacon.Text;
        }

        return nearest;
    }

    /// <summary>The eye an AI looks round with.</summary>
    private bool TryGetEye(EntityUid ai, out EntityUid eye)
    {
        eye = default;
        if (!_stationAi.TryGetCore(ai, out var core)
            || core.Comp is not { Remote: true, RemoteEntity: { } remote }
            || TerminatingOrDeleted(remote))
            return false;

        eye = remote;
        return true;
    }

    /// <summary>Moves an AI's view to something it found. False if that has gone out of sight, or the AI isn't looking round.</summary>
    public bool GoTo(EntityUid ai, Place place)
    {
        if (Transform(ai).GridUid is not { } ship)
            return false;

        var to = place.At;
        if (place.Target is { } target)
        {
            if (TerminatingOrDeleted(target)
                || Transform(target).GridUid != ship
                || place.Kind == WGAiFoundKind.Person && !IsShown(ai, target)
                || place.Kind == WGAiFoundKind.Machine && !_sight.Reports(target))
                return false;

            to = _transform.WithEntityId(Transform(target).Coordinates, ship).Position;
        }

        if (!TryGetEye(ai, out var eye))
            return false;

        // A body camera feed would keep the view where it is.
        RemComp<RatOverwatchWatchingComponent>(ai);
        var from = Vector2.Transform(_transform.GetWorldPosition(eye), _transform.GetInvWorldMatrix(ship));
        _transform.SetCoordinates(eye, new EntityCoordinates(ship, to));
        if (TryComp<ActorComponent>(ai, out var actor))
            RaiseNetworkEvent(new WGAiTrailEvent(GetNetEntity(ship), from, to), actor.PlayerSession);
        return true;
    }

    /// <summary>Whether a camera shows an AI somebody who isn't cloaked or disguised. A shape doesn't count, as it has no name.</summary>
    private bool IsShown(EntityUid ai, EntityUid person)
    {
        if (_sight.IsKeptFrom(ai, person) || _alarms.IsHidden(person))
            return false;

        return _sight.IsShown(person) ?? Transform(person).GridUid is { } ship
            && TryComp<BroadphaseComponent>(ship, out var broadphase)
            && TryComp<MapGridComponent>(ship, out var grid)
            && _stationAi.WGSees(ai, (ship, broadphase, grid), _map.LocalToTile(ship, grid, Transform(person).Coordinates));
    }

    private static bool Matches(string name, string text) => name.Contains(text, StringComparison.CurrentCultureIgnoreCase);
}
