using System.Linq;
using System.Numerics;
using Content.Shared._WG.Ghost;
using Content.Shared.Localizations;
using Robust.Shared.Map;

namespace Content.Client._WG.Ghost;

/// <summary>The ghost menu's tabs.</summary>
public enum GhostMenuTab : byte
{
    /// <summary>People and ships, with what is happening to them.</summary>
    People,
    Places,
}

/// <summary>
/// What the ghost menu knows and how it is grouped, apart from any control: the last list, the tab in use, the search and
/// filters, pins and recent targets, and how far each ship and place is.
/// </summary>
public sealed class GhostOrbitModel
{
    /// <summary>The most recent targets kept, and the most of them shown.</summary>
    private const int RecentCount = 12;
    private const int RecentShown = 5;

    /// <summary>NPC rows past this wait for a narrower search.</summary>
    public const int MaxNpcRows = 150;

    public readonly GhostOrbitFilter Filter = new();
    public GhostMenuGrouping Grouping;

    /// <summary>The tab in use. It lasts for the round.</summary>
    public GhostMenuTab Tab;

    /// <summary>The sections of the Places tab, in order.</summary>
    public IReadOnlyList<WGGhostPlacesPrototype> Sections = Array.Empty<WGGhostPlacesPrototype>();

    /// <summary>The factions the filter lists with nobody of them there: those a player can take a job in.</summary>
    public IReadOnlyList<GhostOrbitFaction> Factions = Array.Empty<GhostOrbitFaction>();

    /// <summary>The statuses the filter lists with nobody in them, in order.</summary>
    private static readonly GhostOrbitCategory[] Statuses =
    {
        GhostOrbitCategory.Alive,
        GhostOrbitCategory.Critical,
        GhostOrbitCategory.Disconnected,
        GhostOrbitCategory.Dead,
    };

    /// <summary>The key of the group the ghost last picked somebody from, for Next and Previous, or null.</summary>
    public string? TourGroup;

    /// <summary>Pinned targets and the ones orbited last, newest first. They last for the round.</summary>
    public readonly List<NetEntity> Pins = new();
    public readonly List<NetEntity> Recent = new();

    public List<GhostOrbitTarget> Targets { get; private set; } = new();
    public int Npcs { get; private set; }
    public bool NpcsListed { get; private set; }
    public bool Admin { get; private set; }

    /// <summary>Each target by entity, events left out, and what the search looks through, in the order of <see cref="Targets"/>.</summary>
    private readonly Dictionary<NetEntity, GhostOrbitTarget> _byEntity = new();

    /// <summary>The first listed event about each entity.</summary>
    private readonly Dictionary<NetEntity, GhostOrbitTarget> _eventAt = new();

    /// <summary>The first listed ship of each owner.</summary>
    private readonly Dictionary<NetEntity, GhostOrbitTarget> _ownedShips = new();
    private readonly List<string> _haystacks = new();
    private readonly List<GhostOrbitTarget> _notices = new();

    /// <summary>How many people are aboard each hull, and in or over each world.</summary>
    private readonly Dictionary<NetEntity, int> _aboard = new();
    private readonly Dictionary<string, int> _inPlace = new();

    /// <summary>Distances as last measured. Following somebody would reorder the list all the time otherwise.</summary>
    private readonly Dictionary<NetEntity, float?> _distances = new();
    private MapCoordinates _origin = MapCoordinates.Nullspace;
    private bool _measureNext;

    private int _burrowedLarva;

    /// <summary>Takes in a new list.</summary>
    public void Set(GhostOrbitTargetsEvent ev)
    {
        Targets = ev.Targets;
        Npcs = ev.Npcs;
        NpcsListed = ev.NpcsListed;
        Admin = ev.Admin;
        _burrowedLarva = ev.BurrowedLarva;

        // The distances asked for last were worked out from an older list.
        if (_measureNext)
            _distances.Clear();
        _measureNext = false;

        _byEntity.Clear();
        _eventAt.Clear();
        _ownedShips.Clear();
        _aboard.Clear();
        _inPlace.Clear();
        foreach (var target in Targets)
        {
            if (target.Category != GhostOrbitCategory.Interest)
                _byEntity[target.Entity] = target;
            else
                _eventAt.TryAdd(target.Entity, target);
            if (target.Category == GhostOrbitCategory.Ship && target.Owner.Valid)
                _ownedShips.TryAdd(target.Owner, target);
            if (!IsPerson(target))
                continue;

            if (target.Hull.Valid)
                _aboard[target.Hull] = _aboard.GetValueOrDefault(target.Hull) + 1;
            if (target.Place != null)
                _inPlace[target.Place] = _inPlace.GetValueOrDefault(target.Place) + 1;
        }

        _haystacks.Clear();
        foreach (var target in Targets)
        {
            _haystacks.Add(Haystack(target));
        }

        // The server leaves out what is old or gone, so its notices replace the ones here.
        _notices.Clear();
        foreach (var notice in ev.Notices)
        {
            InsertNotice(notice);
        }

        CheckHeld();
    }

    /// <summary>Forgets the list, and with it everything only an admin may know.</summary>
    public void Clear()
    {
        Held = null;
        Set(new GhostOrbitTargetsEvent(new List<GhostOrbitTarget>()));
        _distances.Clear();
    }

    /// <summary>Forgets the round.</summary>
    public void Reset()
    {
        Clear();
        Pins.Clear();
        Recent.Clear();
        TourGroup = null;
        Tab = GhostMenuTab.People;
        Filter.Clear();
        _origin = MapCoordinates.Nullspace;
    }

    /// <summary>Adds a ghost notice to the live events, in place of the same one sent before.</summary>
    public void AddNotice(GhostNoticeEvent notice)
    {
        InsertNotice(notice);
        CheckHeld();
    }

    private void InsertNotice(GhostNoticeEvent notice)
    {
        _notices.RemoveAll(known => known.Entity == notice.Source && known.Name == notice.Title);
        _notices.Insert(0, new GhostOrbitTarget
        {
            Entity = notice.Source,
            Name = notice.Title,
            Detail = notice.Text,
            Prototype = notice.Prototype,
            Category = GhostOrbitCategory.Interest,
            StartedAt = notice.SentAt,
        });

        if (_notices.Count > 16)
            _notices.RemoveAt(_notices.Count - 1);
    }

    public bool TryGet(NetEntity entity, out GhostOrbitTarget target) => _byEntity.TryGetValue(entity, out target);

    /// <summary>The name of a listed ship or place, or null.</summary>
    public string? HullName(NetEntity hull)
    {
        return hull.Valid && _byEntity.TryGetValue(hull, out var known) ? known.Name : null;
    }

    public bool IsShip(NetEntity entity) => _byEntity.TryGetValue(entity, out var known) && known.Category == GhostOrbitCategory.Ship;

    /// <summary>The name of the ship or place a target is aboard, or null for one that is a hull itself.</summary>
    public string? AboardOf(GhostOrbitTarget target) => target.Hull == target.Entity ? null : HullName(target.Hull);

    /// <summary>Where a target is: the ship or station it is aboard, else its place.</summary>
    public string Where(GhostOrbitTarget target) => AboardOf(target) ?? PlaceName(target.Place);

    /// <summary>How many people are at a place: aboard a hull, or in and over a world.</summary>
    public int PeopleAt(GhostOrbitTarget place)
    {
        if (place.Planet is { } planet)
            return planet.Space + planet.Orbit + planet.Planetside;
        if (place.Hull.Valid && place.Hull == place.Entity)
            return _aboard.GetValueOrDefault(place.Hull);

        return place.Category == GhostOrbitCategory.Place ? _inPlace.GetValueOrDefault(place.Name) : 0;
    }

    /// <summary>The layers of a planet the viewer may go to.</summary>
    public static GhostPlanetLayer[] LayersOf(GhostPlanetPeople planet)
    {
        return planet.Surface
            ? new[] { GhostPlanetLayer.Space, GhostPlanetLayer.Orbit, GhostPlanetLayer.Planetside }
            : new[] { GhostPlanetLayer.Space };
    }

    /// <summary>The layer of a planet with the most people, or space when nobody is at any.</summary>
    public static GhostPlanetLayer Busiest(GhostPlanetPeople planet)
    {
        var busiest = GhostPlanetLayer.Space;
        foreach (var layer in LayersOf(planet))
        {
            if (planet.At(layer) > planet.At(busiest))
                busiest = layer;
        }

        return busiest;
    }

    public static string LayerName(GhostPlanetLayer layer) => Loc.GetString($"wg-ghost-orbit-layer-{layer.ToString().ToLowerInvariant()}");

    /// <summary>Whether a warp point only says again what its place is called.</summary>
    private bool Repeats(GhostOrbitTarget point) => point.Category == GhostOrbitCategory.Location && HullName(point.Hull) == point.Name;

    /// <summary>
    /// Whether a target may be a row of its own. A named point of a place is one only in an admin's search: nobody else is
    /// to find what their list doesn't show.
    /// </summary>
    private bool HasRow(GhostOrbitTarget target)
    {
        return target.Category != GhostOrbitCategory.Location || Admin && Filter.Searching && !Repeats(target);
    }

    /// <summary>The named warp points of a place, by name, without the one that only repeats its own.</summary>
    public List<GhostOrbitTarget> PointsOf(GhostOrbitTarget place)
    {
        return Targets.Where(point => point.Category == GhostOrbitCategory.Location && point.Hull == place.Entity && !Repeats(point))
            .OrderBy(point => point.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>The listed ship whose owner a target is, or null.</summary>
    public GhostOrbitTarget? OwnedShip(GhostOrbitTarget target) => _ownedShips.TryGetValue(target.Entity, out var ship) ? ship : null;

    /// <summary>Puts a target at the head of the recent ones.</summary>
    public void Remember(NetEntity entity)
    {
        Recent.Remove(entity);
        Recent.Insert(0, entity);
        if (Recent.Count > RecentCount)
            Recent.RemoveAt(Recent.Count - 1);
    }

    /// <summary>Pins a target, or lets a pinned one go.</summary>
    public void TogglePin(NetEntity entity)
    {
        if (!Pins.Remove(entity))
            Pins.Add(entity);
    }

    /// <summary>Works out how far every ship and site is from here. Until the next call the order rests on it.</summary>
    public void Measure(MapCoordinates origin)
    {
        _origin = origin;
        _measureNext = true;
        _distances.Clear();
    }

    public static bool IsPerson(GhostOrbitTarget target)
    {
        return target.Category is GhostOrbitCategory.Alive or GhostOrbitCategory.Critical or GhostOrbitCategory.Xenonid
            or GhostOrbitCategory.Disconnected or GhostOrbitCategory.Dead;
    }

    /// <summary>Whether a target is one of the Places tab's.</summary>
    public static bool IsPlace(GhostOrbitTarget target)
    {
        return target.Category is GhostOrbitCategory.Place or GhostOrbitCategory.Location or GhostOrbitCategory.PlanetPoi
            or GhostOrbitCategory.Object;
    }

    public static bool IsAlive(GhostOrbitTarget target)
    {
        return !target.Disconnected && target.Category is GhostOrbitCategory.Alive or GhostOrbitCategory.Critical or GhostOrbitCategory.Xenonid;
    }

    /// <summary>A target's status in a word.</summary>
    public static string Status(GhostOrbitTarget target)
    {
        var category = target.Disconnected ? GhostOrbitCategory.Disconnected : target.Category;
        return Loc.GetString($"wg-ghost-orbit-status-{category.ToString().ToLowerInvariant()}");
    }

    /// <summary>A target's faction tag; the unaligned have one too.</summary>
    public static string Tag(GhostOrbitTarget target)
    {
        return target.FactionTag ?? Loc.GetString("wg-ghost-orbit-tag-independent");
    }

    public static string PlaceName(string? place) => place ?? Loc.GetString("wg-ghost-orbit-place-unknown");

    /// <summary>Everybody the search and the filters leave, for the table.</summary>
    public List<GhostOrbitTarget> People()
    {
        var people = new List<GhostOrbitTarget>();
        for (var i = 0; i < Targets.Count; i++)
        {
            if (IsPerson(Targets[i]) && Shown(i))
                people.Add(Targets[i]);
        }

        return people;
    }

    /// <summary>The sections of the tab in use, in order.</summary>
    public List<GhostOrbitGroup> Build() => Build(Tab);

    /// <summary>A tab's sections in order, with only what the search and the filters leave.</summary>
    public List<GhostOrbitGroup> Build(GhostMenuTab tab)
    {
        var groups = new List<GhostOrbitGroup>();
        if (tab == GhostMenuTab.Places)
        {
            AddPinned(groups, places: true);
            AddSections(groups);
            return groups;
        }

        AddEvents(groups);
        AddPinned(groups, places: false);

        switch (Grouping)
        {
            case GhostMenuGrouping.Faction:
                AddFactions(groups);
                break;
            case GhostMenuGrouping.Status:
                AddStatuses(groups);
                break;
            case GhostMenuGrouping.Company:
                AddCompanies(groups);
                break;
            default:
                AddHulls(groups);
                break;
        }

        AddCategory(groups, GhostOrbitGroup.Ghosts, GhostOrbitCategory.Ghost, WGGhostHue.Blue);
        AddNpcs(groups);
        return groups;
    }

    /// <summary>How many targets a search leaves in a tab.</summary>
    public int Hits(GhostMenuTab tab)
    {
        var hits = tab == GhostMenuTab.People ? EventRows().Count : 0;
        for (var i = 0; i < Targets.Count; i++)
        {
            var target = Targets[i];
            if (target.Category != GhostOrbitCategory.Interest && IsPlace(target) == (tab == GhostMenuTab.Places) && Shown(i) && HasRow(target))
                hits++;
        }

        return hits;
    }

    /// <summary>
    /// The row the search most likely means: a name that is or starts with it, then a name or username with a word that
    /// does, then anything else that matched; the living before the dead. The table has only people to pick from.
    /// </summary>
    public GhostOrbitTarget? BestMatch(List<GhostOrbitGroup> groups, bool peopleOnly = false)
    {
        GhostOrbitTarget? best = null;
        var bestScore = int.MaxValue;
        var query = string.Join(' ', Filter.Words);
        foreach (var group in groups)
        {
            if (group.Key == GhostOrbitGroup.Pinned)
                continue;

            foreach (var row in group.Rows)
            {
                Consider(row);
            }

            // A ship with nobody aboard has a header and no row. The header of one the search or the filters leave out is only
            // there for whoever is aboard.
            if (!peopleOnly && group.Jump.Valid && _byEntity.TryGetValue(group.Jump, out var hull) && Passes(hull, Haystack(hull)))
                Consider(hull);
        }

        return best;

        void Consider(GhostOrbitTarget target)
        {
            if (peopleOnly && !IsPerson(target))
                return;

            var score = Score(target, query);
            if (score >= bestScore)
                return;

            bestScore = score;
            best = target;
        }
    }

    private static int Score(GhostOrbitTarget target, string query)
    {
        var name = target.Name.ToLowerInvariant();
        var username = target.Username?.ToLowerInvariant() ?? string.Empty;
        var score = 8;
        if (query.Length > 0)
        {
            if (name == query || username == query)
                score = 0;
            else if (name.StartsWith(query, StringComparison.Ordinal))
                score = 2;
            else if (username.StartsWith(query, StringComparison.Ordinal) || name.Split(' ').Any(word => word.StartsWith(query, StringComparison.Ordinal)))
                score = 4;
            else if (name.Contains(query, StringComparison.Ordinal))
                score = 6;
        }

        return target.Category is GhostOrbitCategory.Dead or GhostOrbitCategory.Npc or GhostOrbitCategory.Ghost ? score + 1 : score;
    }

    /// <summary>Whom Next or Previous goes to from a target, by the player's setting. Null when there is nobody else.</summary>
    public NetEntity? Step(List<GhostOrbitGroup> groups, NetEntity from, int step, GhostMenuNext mode)
    {
        var tour = Tour(groups, from, mode);
        if (tour.Count == 0)
            return null;

        var at = tour.IndexOf(from);
        var next = at < 0 ? step > 0 ? 0 : tour.Count - 1 : (at + step + tour.Count) % tour.Count;
        return tour[next] == from ? null : tour[next];
    }

    private List<NetEntity> Tour(List<GhostOrbitGroup> groups, NetEntity from, GhostMenuNext mode)
    {
        var places = Tab == GhostMenuTab.Places;
        switch (mode)
        {
            case GhostMenuNext.MostWatched:
                return Targets.Where(t => IsPlace(t) == places && t.Category is not (GhostOrbitCategory.Location or GhostOrbitCategory.Ghost))
                    .OrderByDescending(t => t.Followers)
                    .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(t => t.Entity)
                    .Distinct()
                    .ToList();
            case GhostMenuNext.EveryoneAlive when !places:
                return RowsIn(groups, IsAlive);
        }

        // A search is one tour across all it found: people, ships and events alike.
        if (Filter.Searching)
            return Found(groups);

        // The group they were picked from. Failing that the one they are in, which for a person is not the events.
        var candidates = groups.Where(group => group.Key == TourGroup)
            .Concat(groups.Where(group => group.Key is not (GhostOrbitGroup.Pinned or GhostOrbitGroup.Events)))
            .Concat(groups.Where(group => group.Key == GhostOrbitGroup.Events && !_byEntity.ContainsKey(from)));
        foreach (var group in candidates)
        {
            var rows = group.Rows.Select(row => row.Entity).Distinct().ToList();
            if (rows.Count > 1 && rows.Contains(from))
                return rows;
        }

        // From a ship, the next ship. From somebody alone in their group, everybody.
        var hulls = groups.Where(group => group.Jump.Valid).Select(group => group.Jump).ToList();
        return hulls.Contains(from) ? hulls : RowsIn(groups, places ? IsPlace : IsPerson);
    }

    /// <summary>
    /// Everything a search found, as it is listed. A header counts when its ship passes the search and the filters itself, and
    /// not when it is only there for whoever is aboard.
    /// </summary>
    private List<NetEntity> Found(List<GhostOrbitGroup> groups)
    {
        var found = new List<NetEntity>();
        foreach (var group in groups)
        {
            if (group.Key == GhostOrbitGroup.Pinned)
                continue;

            if (group.Jump.Valid && _byEntity.TryGetValue(group.Jump, out var hull) && Passes(hull, Haystack(hull)))
                found.Add(group.Jump);
            found.AddRange(group.Rows.Select(row => row.Entity));
        }

        return found.Distinct().ToList();
    }

    private static List<NetEntity> RowsIn(List<GhostOrbitGroup> groups, Func<GhostOrbitTarget, bool> which)
    {
        return groups.Where(group => group.Key != GhostOrbitGroup.Pinned)
            .SelectMany(group => group.Rows)
            .Where(which)
            .Select(row => row.Entity)
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// The order to show things in. While it is frozen, what is there keeps its place, what is gone leaves and what is new
    /// goes to the end.
    /// </summary>
    public static List<T> KeepOrder<T>(IReadOnlyList<T> shown, List<T> wanted, bool frozen) where T : notnull
    {
        if (!frozen)
            return wanted;

        var left = new HashSet<T>(wanted);
        var order = new List<T>(wanted.Count);
        foreach (var item in shown)
        {
            if (left.Remove(item))
                order.Add(item);
        }

        foreach (var item in wanted)
        {
            if (left.Remove(item))
                order.Add(item);
        }

        return order;
    }

    private bool Shown(int index)
    {
        return Passes(Targets[index], _haystacks[index]);
    }

    /// <summary>Whether the search and the filters leave a target.</summary>
    private bool Passes(GhostOrbitTarget target, string haystack)
    {
        return Filter.Matches(haystack) && Filter.Allows(target, Tag(target), WorldOf(target));
    }

    /// <summary>
    /// The entries of a drop-down for the tab in use, each with how many rows it would leave next to the search and the other
    /// drop-downs. Entries without any are left out, but not one that is picked, or nobody could let go of it, and none of
    /// <see cref="Factions"/> or <see cref="Statuses"/>.
    /// </summary>
    public List<GhostOrbitOption> Options(GhostOrbitFilterKind kind)
    {
        var picks = Filter.Picks(kind);
        var found = new Dictionary<string, (int Count, int Order, string Name, Color? Color)>();
        for (var i = 0; i < Targets.Count; i++)
        {
            var target = Targets[i];
            if (target.Category is GhostOrbitCategory.Interest or GhostOrbitCategory.Npc || IsPlace(target) != (Tab == GhostMenuTab.Places)
                || !HasRow(target) || EntryOf(kind, target) is not { } entry)
                continue;

            // A picked one keeps its name, colour and place while the other filters leave none of it.
            var counts = Filter.Matches(_haystacks[i]) && Filter.Allows(target, Tag(target), WorldOf(target), kind);
            if (counts || picks.Contains(entry.Key))
                found[entry.Key] = (found.GetValueOrDefault(entry.Key).Count + (counts ? 1 : 0), entry.Order, entry.Name, entry.Color);
        }

        if (kind == GhostOrbitFilterKind.Faction)
        {
            foreach (var faction in Factions)
            {
                found.TryAdd(faction.Tag, (0, 0, faction.Name, faction.Color));
            }
        }

        if (kind == GhostOrbitFilterKind.Status && Tab == GhostMenuTab.People)
        {
            foreach (var status in Statuses.Select(category => category.ToString()))
            {
                found.TryAdd(status, (0, StatusOrder(status), StatusName(status), null));
            }
        }

        foreach (var pick in picks)
        {
            if (!found.ContainsKey(pick))
                found[pick] = (0, StatusOrder(pick), kind == GhostOrbitFilterKind.Status ? StatusName(pick) : pick, null);
        }

        return found.OrderBy(entry => entry.Value.Order)
            .ThenBy(entry => entry.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(entry => new GhostOrbitOption(entry.Key, entry.Value.Name, entry.Value.Color, entry.Value.Count, picks.Contains(entry.Key),
                kind != GhostOrbitFilterKind.Where && entry.Value.Count == 0))
            .ToList();
    }

    /// <summary>
    /// The letters of the picked factions when the tab in use has nothing of any of them, whatever else narrows it. Null when
    /// none is picked or there is something of one.
    /// </summary>
    public string? AbsentFactions()
    {
        if (Filter.Factions.Count == 0)
            return null;

        foreach (var target in Targets)
        {
            if (target.Category is not (GhostOrbitCategory.Interest or GhostOrbitCategory.Npc or GhostOrbitCategory.Ghost)
                && IsPlace(target) == (Tab == GhostMenuTab.Places) && HasRow(target) && Filter.Factions.Contains(Tag(target)))
                return null;
        }

        return ContentLocalizationManager.FormatListToOr(Filter.Factions.OrderBy(tag => tag, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    /// <summary>What a target stands under in a drop-down, or null when it has no place there.</summary>
    private static (string Key, int Order, string Name, Color? Color)? EntryOf(GhostOrbitFilterKind kind, GhostOrbitTarget target)
    {
        switch (kind)
        {
            case GhostOrbitFilterKind.Faction:
                return target.Category == GhostOrbitCategory.Ghost ? null
                    : (Tag(target), 0, target.Faction ?? Loc.GetString("wg-ghost-orbit-faction-independent"), target.FactionColor);
            case GhostOrbitFilterKind.Status:
                var status = GhostOrbitFilter.StatusOf(target).ToString();
                return IsPerson(target) ? (status, StatusOrder(status), StatusName(status), null) : null;
            default:
                // A planet's body hangs in the sector, and stands with the worlds.
                var where = WorldOf(target);
                return (where, target.Planet != null ? 1 : target.PlaceOrder, where, null);
        }
    }

    public static string StatusName(string status) => Loc.GetString($"wg-ghost-orbit-status-{status.ToLowerInvariant()}");

    private static int StatusOrder(string status)
    {
        return status switch
        {
            nameof(GhostOrbitCategory.Alive) => 0,
            nameof(GhostOrbitCategory.Critical) => 1,
            nameof(GhostOrbitCategory.Disconnected) => 2,
            nameof(GhostOrbitCategory.Dead) => 3,
            _ => 4,
        };
    }

    /// <summary>The place a target is filtered by. A world is its own; its body hangs in the sector.</summary>
    public static string WorldOf(GhostOrbitTarget target)
    {
        return PlaceName(target.Category == GhostOrbitCategory.Place && !target.Hull.Valid ? target.Name : target.Place);
    }

    private string Haystack(GhostOrbitTarget target)
    {
        var words = new List<string>
        {
            target.Name,
            Loc.GetString($"wg-ghost-orbit-search-{(target.Disconnected ? GhostOrbitCategory.Disconnected : target.Category).ToString().ToLowerInvariant()}"),
            PlaceName(target.Place),
        };
        Add(target.Detail);
        Add(target.Faction);
        Add(target.Company);
        Add(target.CompanyTag);
        Add(HullName(target.Hull));
        Add(target.OwnerName);
        Add(target.Username);
        if (IsPerson(target) || target.Category == GhostOrbitCategory.Ship || target.FactionTag != null)
            words.Add(Tag(target));
        if (target.Planet is { } planet)
            words.AddRange(LayersOf(planet).Select(LayerName));
        if (target.Section is { } id && Sections.FirstOrDefault(known => known.ID == id.Id) is { } section)
            words.Add(Loc.GetString(section.Name));

        return string.Join(' ', words).ToLowerInvariant();

        void Add(string? text)
        {
            if (!string.IsNullOrEmpty(text))
                words.Add(text);
        }
    }

    /// <summary>The event the player is looking at. Once it is over it stays in the list, marked as over, until they let go of it.</summary>
    public GhostOrbitTarget? Held { get; private set; }

    /// <summary>Whether <see cref="Held"/> is over: neither the last list nor a notice has it any more.</summary>
    public bool HeldIsOver { get; private set; }

    /// <summary>Keeps an event in the list, or lets go of the one kept.</summary>
    public void Hold(GhostOrbitTarget? target)
    {
        Held = target is { Category: GhostOrbitCategory.Interest } ? target : null;
        CheckHeld();
    }

    /// <summary>Whether a row is the held event after its end.</summary>
    public bool IsOver(GhostOrbitTarget target)
    {
        return HeldIsOver && Held is { } held && target.Category == GhostOrbitCategory.Interest
            && GhostOrbitRowKey.Of(target) == GhostOrbitRowKey.Of(held);
    }

    /// <summary>Takes the held event over as the list has it now, or notes that it is over.</summary>
    private void CheckHeld()
    {
        HeldIsOver = false;
        if (Held is not { } held)
            return;

        // A notice has no key. Once the server lists what it was about as an event by itself, that takes its place, unless only
        // the notice is what the player searches for. Other events about it are others.
        var key = GhostOrbitRowKey.Of(held);
        if (held.EventKey == null)
        {
            var listed = $"interest:{held.Entity}";
            var at = Targets.FindIndex(target => target.EventKey == listed);
            if (at >= 0 && (Filter.Matches(_haystacks[at]) || _notices.All(notice => GhostOrbitRowKey.Of(notice) != key)))
                key = new GhostOrbitRowKey(held.Entity, listed);
        }

        foreach (var target in Targets.Concat(_notices))
        {
            if (target.Category != GhostOrbitCategory.Interest || GhostOrbitRowKey.Of(target) != key)
                continue;

            Held = target;
            return;
        }

        HeldIsOver = true;
    }

    /// <summary>What is happening that the search leaves. A pick in a drop-down puts all of it away.</summary>
    private List<GhostOrbitTarget> EventRows()
    {
        var rows = new List<GhostOrbitTarget>();
        if (Filter.Count > 0)
            return rows;

        for (var i = 0; i < Targets.Count; i++)
        {
            if (Targets[i].Category == GhostOrbitCategory.Interest && Filter.Matches(_haystacks[i]))
                rows.Add(Targets[i]);
        }

        // A notice about something still listed as an event says nothing new, unless the player is looking at it.
        foreach (var notice in _notices)
        {
            var looked = !HeldIsOver && Held is { } open && GhostOrbitRowKey.Of(open) == GhostOrbitRowKey.Of(notice);
            if ((looked || rows.All(row => row.Entity != notice.Entity)) && Filter.Matches($"{notice.Name} {notice.Detail}".ToLowerInvariant()))
                rows.Add(notice);
        }

        if (HeldIsOver && Held is { } held && Filter.Matches(Haystack(held)))
            rows.Add(held);

        return rows;
    }

    private void AddEvents(List<GhostOrbitGroup> groups)
    {
        var group = new GhostOrbitGroup(GhostOrbitGroup.Events, Loc.GetString("wg-ghost-orbit-group-events")) { Hue = WGGhostHue.Orange };
        group.Rows.AddRange(EventRows()
            .OrderBy(IsOver)
            .ThenByDescending(row => row.Urgency)
            .ThenByDescending(row => row.StartedAt ?? TimeSpan.Zero)
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase));
        AddCounted(groups, group);
    }

    /// <summary>A target by its own row, or by its event's when it has no other, as the spot of a ping has none.</summary>
    private GhostOrbitTarget? Listed(NetEntity entity)
    {
        return _byEntity.TryGetValue(entity, out var target) || _eventAt.TryGetValue(entity, out target) ? target : null;
    }

    /// <summary>What is pinned and what was orbited last, each in the tab it belongs to.</summary>
    private void AddPinned(List<GhostOrbitGroup> groups, bool places)
    {
        // Statuses leave the places as they are.
        if (Filter.Searching || (places ? Filter.Factions.Count + Filter.Places.Count : Filter.Count) > 0)
            return;

        var group = new GhostOrbitGroup(GhostOrbitGroup.Pinned, Loc.GetString("wg-ghost-orbit-group-pinned")) { Hue = WGGhostHue.Yellow };
        foreach (var entity in Pins)
        {
            if (Listed(entity) is { } target && IsPlace(target) == places)
                group.Rows.Add(target);
        }

        var recent = 0;
        foreach (var entity in Recent)
        {
            if (recent >= RecentShown)
                break;
            if (Pins.Contains(entity) || Listed(entity) is not { } target || IsPlace(target) != places)
                continue;

            group.Rows.Add(target);
            recent++;
        }

        AddCounted(groups, group);
    }

    /// <summary>
    /// The Places tab: a group for each section, its places by name, and a faction's together. A named point of a place is
    /// a button in the place's opened row, and a row only in an admin's search.
    /// </summary>
    private void AddSections(List<GhostOrbitGroup> groups)
    {
        foreach (var section in Sections)
        {
            var group = new GhostOrbitGroup($"{GhostOrbitGroup.Section}{section.ID}", Loc.GetString(section.Name))
            {
                Hue = section.Hue,
                Folded = section.Folded,
            };
            var rows = new List<GhostOrbitTarget>();
            for (var i = 0; i < Targets.Count; i++)
            {
                var target = Targets[i];
                if (!IsPlace(target) || !Shown(i) || !HasRow(target))
                    continue;

                // A point goes where its place is.
                var of = target.Category == GhostOrbitCategory.Location && _byEntity.TryGetValue(target.Hull, out var place) ? place.Section : target.Section;
                if (of?.Id == section.ID)
                    rows.Add(target);
            }

            group.Rows.AddRange(rows.OrderBy(row => section.Kind == WGGhostPlaceKind.Faction ? row.Faction ?? string.Empty : string.Empty, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase));
            AddCounted(groups, group);
        }
    }

    /// <summary>
    /// A group for each ship, and for each other hull with people aboard, nearest first; then one for everybody afloat or on
    /// foot in each place.
    /// </summary>
    private void AddHulls(List<GhostOrbitGroup> groups)
    {
        var hulls = new Dictionary<string, GhostOrbitGroup>();
        for (var i = 0; i < Targets.Count; i++)
        {
            var target = Targets[i];
            if (!IsPerson(target) && target.Category != GhostOrbitCategory.Ship || !Shown(i))
                continue;

            var group = HullGroup(hulls, target);
            if (target.Category == GhostOrbitCategory.Ship)
                continue;

            group.Rows.Add(target);
            group.Count++;
        }

        foreach (var group in hulls.Values)
        {
            Settle(group);
        }

        groups.AddRange(hulls.Values
            .OrderBy(group => group.Distance == null)
            .ThenBy(group => group.Distance ?? 0f)
            .ThenBy(group => group.PlaceOrder)
            .ThenBy(group => group.Place, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group => !group.Jump.Valid)
            .ThenBy(group => group.Title, StringComparer.CurrentCultureIgnoreCase));
    }

    private GhostOrbitGroup HullGroup(Dictionary<string, GhostOrbitGroup> hulls, GhostOrbitTarget target)
    {
        var place = PlaceName(target.Place);
        var known = target.Hull.Valid && _byEntity.ContainsKey(target.Hull);
        var key = known ? $"hull:{target.Hull}" : $"place:{place}";
        if (hulls.TryGetValue(key, out var group))
            return group;

        if (!known)
        {
            // Afloat or on foot. As near as the ghost's own map, after every hull there is a distance to.
            group = new GhostOrbitGroup(key, Loc.GetString("wg-ghost-orbit-group-on-foot", ("place", place)))
            {
                Hue = WGGhostHue.Teal,
                Place = place,
                PlaceOrder = target.PlaceOrder,
                Distance = target.Map == _origin.MapId && target.Map != MapId.Nullspace ? float.MaxValue : null,
            };
        }
        else
        {
            var hull = _byEntity[target.Hull];
            var ship = hull.Category == GhostOrbitCategory.Ship;
            group = new GhostOrbitGroup(key, hull.Name)
            {
                Hue = Sections.FirstOrDefault(section => section.ID == hull.Section?.Id)?.Hue ?? WGGhostHue.None,
                Place = PlaceName(hull.Place),
                PlaceOrder = hull.PlaceOrder,
                Jump = hull.Entity,
                Tag = ship ? Tag(hull) : hull.FactionTag,
                TagColor = hull.FactionColor,
                OwnerName = hull.OwnerName,
                OwnerUsername = ship ? hull.Username : null,
                Owner = hull.Owner,
                Distance = DistanceTo(hull),
            };
        }

        hulls[key] = group;
        return group;
    }

    /// <summary>Orders a hull's rows, the owner first, and finds its owner when they are elsewhere.</summary>
    private void Settle(GhostOrbitGroup group)
    {
        group.OwnerAboard = group.Owner.Valid && group.Rows.Any(row => row.Entity == group.Owner);
        if (!group.OwnerAboard && group.Owner.Valid && _byEntity.TryGetValue(group.Owner, out var owner))
            group.OwnerWhere = Where(owner);

        var rows = group.Rows.OrderBy(row => row.Entity != group.Owner)
            .ThenBy(Rank)
            .ThenBy(row => row.Order)
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        group.Rows.Clear();
        group.Rows.AddRange(rows);
    }

    /// <summary>Metres to a target from where the list was last measured, or null when it is on another map.</summary>
    public float? DistanceTo(GhostOrbitTarget target) => DistanceTo(target.Entity, target.Map, target.Position);
    private float? DistanceTo(NetEntity hull, MapId map, Vector2 position)
    {
        if (_distances.TryGetValue(hull, out var known))
            return known;

        float? distance = map == _origin.MapId && map != MapId.Nullspace ? Vector2.Distance(position, _origin.Position) : null;
        _distances[hull] = distance;
        return distance;
    }

    private void AddFactions(List<GhostOrbitGroup> groups)
    {
        var independent = Loc.GetString("wg-ghost-orbit-faction-independent");
        var members = new List<GhostOrbitTarget>();
        for (var i = 0; i < Targets.Count; i++)
        {
            if ((IsPerson(Targets[i]) && Targets[i].Category != GhostOrbitCategory.Xenonid || Targets[i].Category == GhostOrbitCategory.Ship) && Shown(i))
                members.Add(Targets[i]);
        }

        foreach (var faction in members.GroupBy(t => t.Faction ?? string.Empty)
                     .OrderBy(g => g.Key.Length == 0)
                     .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
        {
            var first = faction.First();
            var group = new GhostOrbitGroup($"faction:{faction.Key}", faction.Key.Length > 0 ? faction.Key : independent)
            {
                Tag = Tag(first),
                TagColor = first.FactionColor,
                Count = faction.Count(IsPerson),
            };
            group.Rows.AddRange(faction.OrderBy(t => t.Category == GhostOrbitCategory.Ship).ThenBy(t => t.Order).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase));
            groups.Add(group);
        }

        AddCategory(groups, "xenonid", GhostOrbitCategory.Xenonid, WGGhostHue.Teal);
    }

    /// <summary>
    /// By the player-run company on somebody's ID. A ship goes with its owner's, where the list says whose it is. Whoever has
    /// none comes last.
    /// </summary>
    private void AddCompanies(List<GhostOrbitGroup> groups)
    {
        var members = new List<(GhostOrbitTarget Target, string Tag, string Name)>();
        for (var i = 0; i < Targets.Count; i++)
        {
            var target = Targets[i];
            if ((!IsPerson(target) || target.Category == GhostOrbitCategory.Xenonid) && target.Category != GhostOrbitCategory.Ship || !Shown(i))
                continue;

            var of = target;
            if (target.Category == GhostOrbitCategory.Ship && target.Owner.Valid && _byEntity.TryGetValue(target.Owner, out var owner))
                of = owner;
            members.Add((target, of.CompanyTag ?? string.Empty, of.Company ?? string.Empty));
        }

        foreach (var company in members.GroupBy(member => member.Tag)
                     .OrderBy(g => g.Key.Length == 0)
                     .ThenBy(g => g.First().Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var none = company.Key.Length == 0;
            var group = new GhostOrbitGroup($"company:{company.Key}", none ? Loc.GetString("wg-ghost-orbit-no-company") : company.First().Name)
            {
                Tag = none ? null : company.Key,
                Hue = none ? WGGhostHue.None : WGGhostHue.Violet,
                Count = company.Count(member => IsPerson(member.Target)),
            };
            group.Rows.AddRange(company.Select(member => member.Target)
                .OrderBy(t => t.Category == GhostOrbitCategory.Ship)
                .ThenBy(t => t.Order)
                .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase));
            groups.Add(group);
        }

        AddCategory(groups, "xenonid", GhostOrbitCategory.Xenonid, WGGhostHue.Teal);
    }

    private void AddStatuses(List<GhostOrbitGroup> groups)
    {
        AddCategory(groups, "alive", GhostOrbitCategory.Alive, WGGhostHue.Green);
        AddCategory(groups, "critical", GhostOrbitCategory.Critical, WGGhostHue.Red);
        AddCategory(groups, "disconnected", GhostOrbitCategory.Disconnected, WGGhostHue.Violet);
        AddCategory(groups, "dead", GhostOrbitCategory.Dead, WGGhostHue.None);
        AddCategory(groups, "xenonid", GhostOrbitCategory.Xenonid, WGGhostHue.Teal);
        AddCategory(groups, "ship", GhostOrbitCategory.Ship, WGGhostHue.Yellow);
    }

    private void AddCategory(List<GhostOrbitGroup> groups, string key, GhostOrbitCategory category, WGGhostHue hue)
    {
        var rows = new List<GhostOrbitTarget>();
        for (var i = 0; i < Targets.Count; i++)
        {
            if (Targets[i].Category == category && Shown(i))
                rows.Add(Targets[i]);
        }

        // By rank among the crew or the hive; everything else has no order of its own.
        var group = new GhostOrbitGroup(key, Loc.GetString($"wg-ghost-orbit-category-{category.ToString().ToLowerInvariant()}")) { Hue = hue };
        group.Rows.AddRange(rows.OrderBy(row => row.Order).ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase));
        if (category == GhostOrbitCategory.Xenonid && _burrowedLarva > 0)
            group.Note = Loc.GetString("wg-ghost-orbit-xenonid-larva", ("count", _burrowedLarva));
        AddCounted(groups, group);
    }

    /// <summary>The NPCs: a count until somebody opens the group or searches, and never more rows than are any use.</summary>
    private void AddNpcs(List<GhostOrbitGroup> groups)
    {
        if (Npcs == 0 || Filter.Count > 0 && !Filter.Searching)
            return;

        var group = new GhostOrbitGroup(GhostOrbitGroup.Npcs, Loc.GetString("wg-ghost-orbit-category-npc"));
        var found = 0;
        for (var i = 0; i < Targets.Count; i++)
        {
            if (Targets[i].Category != GhostOrbitCategory.Npc || !Shown(i))
                continue;

            found++;
            if (group.Rows.Count < MaxNpcRows)
                group.Rows.Add(Targets[i]);
        }

        if (Filter.Searching && found == 0)
            return;

        group.Count = NpcsListed ? found : Npcs;
        if (found > group.Rows.Count)
            group.Note = Loc.GetString("wg-ghost-orbit-npcs-more", ("count", found - group.Rows.Count));
        groups.Add(group);
    }

    private static void AddCounted(List<GhostOrbitGroup> groups, GhostOrbitGroup group)
    {
        if (group.Rows.Count == 0)
            return;

        group.Count = group.Rows.Count;
        groups.Add(group);
    }

    /// <summary>Players alive first, then critical, xenonids, disconnected and dead; ships and places after them.</summary>
    private static int Rank(GhostOrbitTarget target)
    {
        return target.Category switch
        {
            GhostOrbitCategory.Alive => 0,
            GhostOrbitCategory.Critical => 1,
            GhostOrbitCategory.Xenonid => 2,
            GhostOrbitCategory.Disconnected => 3,
            GhostOrbitCategory.Dead => 4,
            GhostOrbitCategory.Ship => 5,
            _ => 6,
        };
    }
}
