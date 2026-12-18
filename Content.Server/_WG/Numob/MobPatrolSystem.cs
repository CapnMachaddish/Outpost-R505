using Content.Shared.Buckle.Components;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Holds what the mobs of one grid share while calm: which patrol areas were walked and when, which areas matter,
/// which bodies nobody has found yet and which doors were seen standing open.
/// </summary>
public sealed partial class MobPatrolSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobSquadSystem _squad = default!;
    [Dependency] private MobSupplySystem _supply = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const int GridCap = 32;

    /// <summary>An ally this close to a death saw it, so the body is not left to be found.</summary>
    private const float WitnessRange = 15f;

    private readonly Dictionary<EntityUid, MobGridPatrol> _grids = new();
    private readonly HashSet<Entity<MobSensesComponent>> _witnesses = new();
    private readonly List<EntityUid> _gone = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobPatrolComponent, ComponentStartup>(OnStartup);

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _grids.Clear();
    }

    /// <summary>The shared record of the mob's home grid, else of the grid it stands on, else its own.</summary>
    public MobGridPatrol Get(EntityUid uid)
    {
        var key = Key(uid);
        if (_grids.TryGetValue(key, out var record))
            return record;

        if (_grids.Count >= GridCap)
            Sweep();

        return _grids[key] = new MobGridPatrol();
    }

    /// <summary>The record of the mob's grid if one was made.</summary>
    public bool TryGet(EntityUid uid, out MobGridPatrol record)
    {
        return _grids.TryGetValue(Key(uid), out record!);
    }

    /// <summary>The mob's home grid, else the grid it stands on, else itself.</summary>
    private EntityUid Key(EntityUid uid)
    {
        return TryComp<MobLeashComponent>(uid, out var leash) && leash.HomeGrid is { } home
            ? home
            : Transform(uid).GridUid ?? uid;
    }

    private void OnStartup(Entity<MobPatrolComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Route.Count > 0)
            ent.Comp.Origin = Transform(ent).Coordinates;
    }

    /// <summary>
    /// Waits out the stop, or skips it when movement failed. Advances on arrival or an actual movement failure; an
    /// interrupted visit keeps its index.
    /// </summary>
    public bool Advance(MobPatrolComponent route, bool blocked)
    {
        var count = route.Route.Count;
        if (route.Index >= count)
            return true;

        if (!blocked)
        {
            route.LeaveAt ??= _timing.CurTime + route.Route[route.Index].Wait;
            if (_timing.CurTime < route.LeaveAt)
                return false;
        }

        route.LeaveAt = null;
        switch (route.Mode)
        {
            case MobPatrolMode.Ordered:
                route.Index++;
                break;
            case MobPatrolMode.Random when count > 1:
                route.Index = (route.Index + 1 + _random.Next(count - 1)) % count;
                break;
            case MobPatrolMode.PingPong when count > 1:
                if (route.Index + route.Direction < 0 || route.Index + route.Direction >= count)
                    route.Direction *= -1;
                route.Index += route.Direction;
                break;
            default:
                route.Index = (route.Index + 1) % count;
                break;
        }

        return true;
    }

    /// <summary>
    /// Whether the patrol area holds a door, a supply point or a seat. The areas are worked out once per grid
    /// and area size.
    /// </summary>
    public bool Matters(MobGridPatrol record, EntityUid gridUid, int areaSize, Vector2i area)
    {
        if (record.Areas.TryGetValue(areaSize, out var areas))
            return areas.Contains(area);

        record.Areas[areaSize] = areas = new HashSet<Vector2i>();
        if (!TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        var size = (float) Math.Max(1, areaSize);
        var children = Transform(gridUid).ChildEnumerator;
        while (children.MoveNext(out var uid))
        {
            if (!HasComp<DoorComponent>(uid) && !_supply.IsPoint(uid) && !HasComp<StrapComponent>(uid))
                continue;

            var tile = _map.LocalToTile(gridUid, grid, Transform(uid).Coordinates);
            areas.Add(new Vector2i((int) MathF.Floor(tile.X / size), (int) MathF.Floor(tile.Y / size)));
        }

        return areas.Contains(area);
    }

    /// <summary>
    /// Whether the patrol area is indoors: at least half its tiles lie under a roof. Worked out once per area. Every
    /// area of a grid with no roof data counts as indoors.
    /// </summary>
    public bool Roofed(MobGridPatrol record, EntityUid gridUid, int areaSize, Vector2i area)
    {
        if (record.Roofed.TryGetValue((areaSize, area), out var roofed))
            return roofed;

        roofed = true;
        if (TryComp<MapGridComponent>(gridUid, out var grid) && TryComp<RoofComponent>(gridUid, out var roof))
        {
            var size = Math.Max(1, areaSize);
            var under = 0;
            for (var x = 0; x < size; x++)
            {
                for (var y = 0; y < size; y++)
                {
                    if (_roof.IsRooved((gridUid, grid, roof), new Vector2i(area.X * size + x, area.Y * size + y)))
                        under++;
                }
            }

            roofed = under * 2 >= size * size;
        }

        record.Roofed[(areaSize, area)] = roofed;
        return roofed;
    }

    /// <summary>
    /// Leaves the body of a mob that died with no awake ally near to be found later, and has its squad miss it.
    /// </summary>
    public void Died(EntityUid uid)
    {
        var position = _transform.GetMapCoordinates(uid);
        _witnesses.Clear();
        _lookup.GetEntitiesInRange(position, WitnessRange, _witnesses);
        foreach (var witness in _witnesses)
        {
            if (witness.Owner != uid
                && HasComp<ActiveNPCComponent>(witness)
                && _mobState.IsAlive(witness)
                && _faction.IsEntityFriendly(uid, witness.Owner))
                return;
        }

        Get(uid).Bodies.Add(uid);
        _squad.Missed(uid);
    }

    /// <summary>Whether the body still waits to be found.</summary>
    public bool Unfound(EntityUid body)
    {
        return Exists(body) && TryGet(body, out var record) && record.Bodies.Contains(body);
    }

    /// <summary>Forgets grids that no longer exist.</summary>
    private void Sweep()
    {
        _gone.Clear();
        foreach (var grid in _grids.Keys)
        {
            if (!Exists(grid))
                _gone.Add(grid);
        }

        foreach (var grid in _gone)
        {
            _grids.Remove(grid);
        }
    }
}

/// <summary>What the calm mobs of one grid share.</summary>
public sealed class MobGridPatrol
{
    /// <summary>When each patrol area was last walked, by area size.</summary>
    public readonly Dictionary<(int Size, Vector2i Area), TimeSpan> Visited = new();

    /// <summary>Areas a patrol found no way to, by area size, and until when they are passed over.</summary>
    public readonly Dictionary<(int Size, Vector2i Area), TimeSpan> Unreachable = new();

    /// <summary>Patrol walks failed in a row; past a few the mob rests a while instead of picking again.</summary>
    public int FailedWalks;

    /// <summary>The areas that hold a door, a supply point or a seat, by area size.</summary>
    public readonly Dictionary<int, HashSet<Vector2i>> Areas = new();

    /// <summary>Whether each patrol area looked at so far is indoors, by area size.</summary>
    public readonly Dictionary<(int Size, Vector2i Area), bool> Roofed = new();

    /// <summary>Bodies no ally has found yet.</summary>
    public readonly List<EntityUid> Bodies = new();

    /// <summary>Doors seen standing open: when first seen, and whether a mob was sent to look.</summary>
    public readonly Dictionary<EntityUid, (TimeSpan Seen, bool Alerted)> Doors = new();
}
