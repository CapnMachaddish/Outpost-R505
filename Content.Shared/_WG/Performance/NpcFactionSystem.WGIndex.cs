using System.Numerics;
using Content.Shared.NPC.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Shared.NPC.Systems;

/// <summary>
/// Files faction members by grid and square, so a search for the mobs round an NPC looks at mobs only instead of every
/// wall, cable and item in range.
/// </summary>
// Squares are in each grid's own frame, so a moving ship doesn't move its crew between them.
public sealed partial class NpcFactionSystem
{
    [Dependency] private IGameTiming _wgTiming = default!;
    [Dependency] private SharedContainerSystem _wgContainers = default!;
    [Dependency] private SharedMapSystem _wgMap = default!;

    private const float WgCellSize = 16f;

    /// <summary>How far past its range a search looks for members that have moved since they were filed, in metres.</summary>
    private const float WgMoveSlack = 4f;

    /// <summary>How far from its centre a member's body may reach, in metres.</summary>
    private const float WgBodyReach = 8f;

    /// <summary>The longest search the squares serve; a longer one is left to the engine.</summary>
    private const float WgMaxRange = 64f;

    /// <summary>New members held before they are all filed again.</summary>
    private const int WgMaxNew = 64;

    private readonly Dictionary<(EntityUid Root, Vector2i Cell), List<Entity<NpcFactionMemberComponent>>> _wgCells = new();
    private readonly Stack<List<Entity<NpcFactionMemberComponent>>> _wgSpareCells = new();

    /// <summary>Members started since the last filing, which every search looks at.</summary>
    private readonly List<Entity<NpcFactionMemberComponent>> _wgNew = new();

    private List<Entity<MapGridComponent>> _wgGrids = new();
    private TimeSpan _wgIndexAge;
    private TimeSpan _wgFiledAt;
    private TimeSpan _wgRefileAt;

    /// <summary>How old the filing may get before a search renews it; zero leaves every search to the engine.</summary>
    public void WgSetIndexAge(TimeSpan age)
    {
        _wgIndexAge = age;
        _wgRefileAt = TimeSpan.Zero;
        _wgNew.Clear();
        _wgCells.Clear();
    }

    /// <summary>Adds the faction members in range of an entity, itself included, as an entity lookup would.</summary>
    public void WgGetNearbyMembers(EntityUid uid, float range, HashSet<Entity<NpcFactionMemberComponent>> result)
    {
        var at = _xform.GetMapCoordinates(uid);
        if (_wgIndexAge <= TimeSpan.Zero || range > WgMaxRange)
        {
            _lookup.GetEntitiesInRange(at, range, result);
            return;
        }

        if (!_wgMap.TryGetMap(at.MapId, out var map))
            return;

        var now = _wgTiming.CurTime;
        if (now >= _wgRefileAt || now < _wgFiledAt || _wgNew.Count > WgMaxNew)
            WgRefile(now);

        var reach = new Vector2(range, range);
        _wgGrids.Clear();
        _wgMap.FindGridsIntersecting(at.MapId, new Box2(at.Position - reach, at.Position + reach), ref _wgGrids, approx: true, includeMap: false);
        foreach (var grid in _wgGrids)
        {
            WgSearch(grid.Owner, at, range, result);
        }

        WgSearch(map.Value, at, range, result);

        foreach (var member in _wgNew)
        {
            if (WgInRange(member, at, range))
                result.Add(member);
        }
    }

    /// <summary>Adds the members filed on one grid or map that are in range now.</summary>
    private void WgSearch(EntityUid root, MapCoordinates at, float range, HashSet<Entity<NpcFactionMemberComponent>> result)
    {
        var centre = Vector2.Transform(at.Position, _xform.GetInvWorldMatrix(root));
        var extent = new Vector2(range + WgMoveSlack, range + WgMoveSlack);
        var min = WgCell(centre - extent);
        var max = WgCell(centre + extent);

        for (var x = min.X; x <= max.X; x++)
        for (var y = min.Y; y <= max.Y; y++)
        {
            if (!_wgCells.TryGetValue((root, new Vector2i(x, y)), out var members))
                continue;

            foreach (var member in members)
            {
                if (WgInRange(member, at, range))
                    result.Add(member);
            }
        }
    }

    private static Vector2i WgCell(Vector2 local)
    {
        return new Vector2i((int) MathF.Floor(local.X / WgCellSize), (int) MathF.Floor(local.Y / WgCellSize));
    }

    /// <summary>Whether a member is in range where it stands now. One in a container counts only in a member's keeping.</summary>
    private bool WgInRange(Entity<NpcFactionMemberComponent> member, MapCoordinates at, float range)
    {
        if (member.Comp.Deleted
            || !TryComp(member.Owner, out TransformComponent? xform)
            || xform.MapID != at.MapId)
            return false;

        var distance = (_xform.GetWorldPosition(xform) - at.Position).LengthSquared();
        if (distance > (range + WgBodyReach) * (range + WgBodyReach))
            return false;

        var body = member.Owner;
        if (_wgContainers.IsEntityOrParentInContainer(body, xform: xform))
        {
            body = WgHolder(body);
            if (!HasComp<NpcFactionMemberComponent>(body))
                return false;

            distance = (_xform.GetWorldPosition(body) - at.Position).LengthSquared();
        }

        if (distance <= range * range)
            return true;

        var nearest = _lookup.GetWorldAABB(body).ClosestPoint(at.Position);
        return (nearest - at.Position).LengthSquared() <= range * range;
    }

    /// <summary>The owner of the outermost container an entity is in, or the entity itself.</summary>
    private EntityUid WgHolder(EntityUid uid)
    {
        var holder = uid;
        while (TryComp(uid, out TransformComponent? xform) && xform.ParentUid.IsValid())
        {
            if (_wgContainers.IsEntityInContainer(uid))
                holder = xform.ParentUid;

            uid = xform.ParentUid;
        }

        return holder;
    }

    /// <summary>Files every faction member where it stands.</summary>
    private void WgRefile(TimeSpan now)
    {
        _wgFiledAt = now;
        _wgRefileAt = now + _wgIndexAge;
        _wgNew.Clear();

        foreach (var (key, members) in _wgCells)
        {
            // Nobody stood here last time, so let the square go.
            if (members.Count == 0)
            {
                _wgCells.Remove(key);
                _wgSpareCells.Push(members);
                continue;
            }

            members.Clear();
        }

        var query = AllEntityQuery<NpcFactionMemberComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if ((xform.GridUid ?? xform.MapUid) is not { } root)
                continue;

            var local = xform.ParentUid == root
                ? xform.LocalPosition
                : Vector2.Transform(_xform.GetWorldPosition(xform), _xform.GetInvWorldMatrix(root));

            var key = (root, WgCell(local));
            if (!_wgCells.TryGetValue(key, out var members))
            {
                members = _wgSpareCells.TryPop(out var spare) ? spare : new List<Entity<NpcFactionMemberComponent>>();
                _wgCells[key] = members;
            }

            members.Add((uid, comp));
        }
    }

    /// <summary>Lets searches see a member that started since the last filing.</summary>
    private void WgMemberStarted(Entity<NpcFactionMemberComponent> ent)
    {
        // Past the limit the next search files everyone again anyway.
        if (_wgIndexAge > TimeSpan.Zero && _wgNew.Count <= WgMaxNew)
            _wgNew.Add(ent);
    }
}
