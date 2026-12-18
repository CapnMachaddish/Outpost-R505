using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server.Chat.Systems;
using Content.Server.NPC.Components;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Chat;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Mustering is numob's rally retreat (<see cref="MobSquadSystem"/>, <c>MobSquadComponent.RetreatMode: Rally</c> from
/// CrewBody): a crew losing a boarding fight pulls back, holds together and pushes as one. This picks the crew's rally
/// point, a post the hostile is neither near nor looking at, keeps the shuttle console and the guns out of it, holds the crew's
/// grudge for as long as it stands together, and has the leader call each move aloud. Whether a crewman can lead one
/// is its skill's <c>MobSquadComponent.Rallies</c>.
/// </summary>
public sealed class WGCrewMusterSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private MobSquadSystem _squad = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _xform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;

    /// <summary>The least room a rally point needs for a hold.</summary>
    private const int MinToHold = 2;

    /// <summary>The closest a hostile may be to a rally point, in tiles, and how far it is taken to see.</summary>
    private const float Standoff = 5f;
    private const float SightRange = 10f;

    /// <summary>How far from the rally point the crew's places are, in tiles, and how far apart.</summary>
    private const int PlaceRange = 2;
    private const float PlaceSpacing = 1.5f;

    private static readonly LocId[] MusterLines = { "wg-crew-muster-1", "wg-crew-muster-2", "wg-crew-muster-3" };
    private static readonly LocId[] PushLines = { "wg-crew-push-1", "wg-crew-push-2", "wg-crew-push-3" };

    private readonly List<EntityUid> _fighters = new();
    private readonly List<EntityUid> _hostiles = new();
    private readonly List<(EntityCoordinates Post, float Travel)> _posts = new();
    private readonly List<(MapCoordinates Spot, float Clear)> _spots = new();
    private readonly List<MapCoordinates> _picked = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCrewComponent, MobSquadRallyJoinEvent>(OnRallyJoin);
        SubscribeLocalEvent<WGCrewComponent, MobSquadRallyPointEvent>(OnRallyPoint);
        SubscribeLocalEvent<WGCrewComponent, MobSquadRallyEvent>(OnRally);
    }

    /// <summary>Only fighters aboard their own ship muster: never the shuttle console, the guns, the radio or a crewman who never fights.</summary>
    private void OnRallyJoin(Entity<WGCrewComponent> ent, ref MobSquadRallyJoinEvent args)
    {
        var (uid, crew) = ent;
        if (!_crew.IsFighter(uid, crew) || _weapons.IsStationCrew(uid)
            || _crew.HomeGrid(uid, crew) is not { } home || Transform(uid).GridUid != home)
            args.Cancelled = true;
    }

    /// <summary>The crew rally at one of its posts aboard (<see cref="PickRally"/>), its places best first.</summary>
    private void OnRallyPoint(Entity<WGCrewComponent> ent, ref MobSquadRallyPointEvent args)
    {
        if (Transform(ent).GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        args.Handled = true;
        _fighters.Clear();
        _fighters.AddRange(args.Followers);
        _hostiles.Clear();
        foreach (var hostile in args.Hostiles)
        {
            if (!TerminatingOrDeleted(hostile) && Transform(hostile).GridUid == gridUid)
                _hostiles.Add(hostile);
        }

        if (!PickRally((gridUid, ent.Comp.Group), grid))
            return;

        foreach (var spot in _picked)
        {
            args.Places.Add(_xform.ToCoordinates(gridUid, spot));
        }
    }

    /// <summary>
    /// While the crew stands together its grudge outlasts any one man's memory of the attack; the leader calls the
    /// muster and the push aloud.
    /// </summary>
    private void OnRally(Entity<WGCrewComponent> ent, ref MobSquadRallyEvent args)
    {
        if (args.Posture != MobSquadRallyPosture.None)
        {
            foreach (var hostile in args.Hostiles)
            {
                if (!TerminatingOrDeleted(hostile) && !_factions.IsIgnored(ent.Owner, hostile))
                    _crew.Grudge(ent, hostile);
            }
        }

        if (ent.Owner != args.Leader || args.Posture == args.Previous)
            return;

        if (args.Posture == MobSquadRallyPosture.Hold)
            Shout(ent, MusterLines);
        else if (args.Posture == MobSquadRallyPosture.Push)
            Shout(ent, PushLines);
    }

    /// <summary>
    /// Picks the rally point and lists its places in <see cref="_picked"/>: of the crew's posts aboard that no hostile
    /// is near or looking at, the one its fighters have the least way to go to that has a place for each of them.
    /// Failing that, the nearest with room for a hold; whoever gets no place covers from where it stands.
    /// </summary>
    private bool PickRally((EntityUid Grid, string Group) key, MapGridComponent grid)
    {
        _posts.Clear();
        var query = EntityQueryEnumerator<WGCrewComponent>();
        while (query.MoveNext(out _, out var crew))
        {
            if (crew.Group != key.Group || crew.Post is not { } post || post.EntityId != key.Grid)
                continue;

            var spot = _xform.ToMapCoordinates(post);
            if (Exposed(spot))
                continue;

            var travel = 0f;
            foreach (var uid in _fighters)
                travel += Vector2.Distance(_xform.GetWorldPosition(uid), spot.Position);
            _posts.Add((post, travel));
        }

        _posts.Sort((a, b) => a.Travel.CompareTo(b.Travel));
        EntityCoordinates? cramped = null;
        foreach (var (post, _) in _posts)
        {
            if (!PickPlaces(key.Grid, grid, post))
                continue;
            if (_picked.Count >= _fighters.Count)
                return true;

            cramped ??= post;
        }

        return cramped is { } tight && PickPlaces(key.Grid, grid, tight);
    }

    /// <summary>Whether a hostile is within the standoff of a spot or has a line of sight to it.</summary>
    private bool Exposed(MapCoordinates spot)
    {
        foreach (var hostile in _hostiles)
        {
            var eyes = _xform.GetMapCoordinates(hostile);
            var distance = Vector2.Distance(eyes.Position, spot.Position);
            if (distance < Standoff
                || distance <= SightRange && _interaction.InRangeUnobstructed(eyes, spot, distance + 0.01f,
                    CollisionGroup.Opaque, e => e == hostile || !Transform(e).Anchored))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Lists in <see cref="_picked"/> the places round the rally point: open floor a straight walk from it, the
    /// farthest from the hostiles first so the line faces the way in, spread apart while the room allows. False when
    /// there is not room for a hold.
    /// </summary>
    private bool PickPlaces(EntityUid gridUid, MapGridComponent grid, EntityCoordinates point)
    {
        var centre = _xform.ToMapCoordinates(point);
        var origin = _maps.TileIndicesFor(gridUid, grid, centre);
        _spots.Clear();
        for (var dx = -PlaceRange; dx <= PlaceRange; dx++)
        {
            for (var dy = -PlaceRange; dy <= PlaceRange; dy++)
            {
                // The post itself is left to whoever works it.
                if (dx == 0 && dy == 0)
                    continue;

                var tile = origin + new Vector2i(dx, dy);
                var spot = _maps.GridTileToWorld(gridUid, grid, tile);
                var distance = Vector2.Distance(spot.Position, centre.Position);
                if (!_maps.TryGetTileRef(gridUid, grid, tile, out var tileRef) || tileRef.Tile.IsEmpty
                    || _turf.IsTileBlocked(tileRef, CollisionGroup.Impassable) || Doorway(gridUid, grid, tile)
                    || !_interaction.InRangeUnobstructed(centre, spot, distance + 0.01f, CollisionGroup.Impassable,
                        e => !Transform(e).Anchored))
                    continue;

                var clear = float.MaxValue;
                foreach (var hostile in _hostiles)
                    clear = Math.Min(clear, Vector2.Distance(_xform.GetWorldPosition(hostile), spot.Position));
                _spots.Add((spot, clear));
            }
        }

        _spots.Sort((a, b) => b.Clear.CompareTo(a.Clear));
        _picked.Clear();
        foreach (var (spot, _) in _spots)
        {
            var spaced = true;
            foreach (var taken in _picked)
                spaced &= Vector2.Distance(taken.Position, spot.Position) >= PlaceSpacing;
            if (spaced)
                _picked.Add(spot);
        }

        // A tight room: shoulder to shoulder beats one man left outside.
        foreach (var (spot, _) in _spots)
        {
            if (_picked.Count >= _fighters.Count)
                break;
            if (!_picked.Contains(spot))
                _picked.Add(spot);
        }

        return _picked.Count >= MinToHold;
    }

    private bool Doorway(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        var anchored = _maps.GetAnchoredEntitiesEnumerator(gridUid, grid, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<DoorComponent>(uid))
                return true;
        }

        return false;
    }

    /// <summary>Says a call aloud. It is the boarder's warning as much as the crew's order, so no speech cooldown holds it back.</summary>
    private void Shout(EntityUid uid, LocId[] lines)
    {
        _chat.TrySendInGameICMessage(uid, Loc.GetString(_random.Pick(lines)), InGameICChatType.Speak,
            hideChat: false, checkRadioPrefix: false);
    }
}
