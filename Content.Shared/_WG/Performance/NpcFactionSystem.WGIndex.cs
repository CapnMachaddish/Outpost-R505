using System.Numerics;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared._WG.Performance;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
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

    private const float WgCellSize = 8f;

    /// <summary>How far past its range a search looks for members that have moved since they were filed, in metres.</summary>
    private const float WgMoveSlack = 4f;

    /// <summary>How far from its centre a member's body may reach, in metres.</summary>
    private const float WgBodyReach = 8f;

    /// <summary>The longest search the squares serve; a longer one is left to the engine.</summary>
    private const float WgMaxRange = 64f;

    /// <summary>New members held before they are all filed again.</summary>
    private const int WgMaxNew = 64;

    /// <summary>Filings between two reads of the same member's body and factions, which seldom change.</summary>
    private const int WgReadEvery = 8;

    private readonly Dictionary<(EntityUid Root, Vector2i Cell), WgCellData> _wgCells = new();
    private readonly Stack<WgCellData> _wgSpareCells = new();

    /// <summary>
    /// Every faction filed on each grid or map, so a search passes over a ship with nobody it is after aboard.
    /// </summary>
    private readonly Dictionary<EntityUid, WgFactionMask> _wgRoots = new();

    /// <summary>Members started since the last filing, which every search looks at.</summary>
    private readonly List<Entity<NpcFactionMemberComponent>> _wgNew = new();

    /// <summary>Members that hold the same set of factions as another, such as a mech and its pilot.</summary>
    private readonly HashSet<Entity<NpcFactionMemberComponent>> _wgSharing = new();

    private readonly HashSet<Entity<NpcFactionMemberComponent>> _wgLookupScratch = new();

    /// <summary>Each faction's bit in a <see cref="WgFactionMask"/>, given out as factions are first met.</summary>
    private readonly Dictionary<ProtoId<NpcFactionPrototype>, int> _wgFactionBits = new();

    private List<Entity<MapGridComponent>> _wgGrids = new();
    private TimeSpan _wgIndexAge;
    private TimeSpan _wgFiledAt;
    private TimeSpan _wgRefileAt;
    private uint _wgFilings;

    /// <summary>How old the filing may get before a search renews it; zero leaves every search to the engine.</summary>
    public void WgSetIndexAge(TimeSpan age)
    {
        _wgIndexAge = age;
        _wgRefileAt = TimeSpan.Zero;
        _wgNew.Clear();
        _wgCells.Clear();
        _wgRoots.Clear();
    }

    /// <summary>
    /// Adds the faction members in range of an entity, itself included, as an entity lookup would. With
    /// <paramref name="only"/> set, adds only members of at least one of those factions.
    /// </summary>
    public void WgGetNearbyMembers(EntityUid uid, float range, HashSet<Entity<NpcFactionMemberComponent>> result,
        HashSet<ProtoId<NpcFactionPrototype>>? only = null)
    {
        WgGetNearbyMembers(_xform.GetMapCoordinates(uid), range, result, only);
    }

    /// <summary>Adds the faction members in range of a point.</summary>
    public void WgGetNearbyMembers(MapCoordinates at, float range, HashSet<Entity<NpcFactionMemberComponent>> result,
        HashSet<ProtoId<NpcFactionPrototype>>? only = null)
    {
        if (_wgIndexAge <= TimeSpan.Zero || range > WgMaxRange)
        {
            if (only == null)
            {
                _lookup.GetEntitiesInRange(at, range, result);
                return;
            }

            _wgLookupScratch.Clear();
            _lookup.GetEntitiesInRange(at, range, _wgLookupScratch);
            foreach (var member in _wgLookupScratch)
            {
                if (member.Comp.Factions.Overlaps(only))
                    result.Add(member);
            }

            _wgLookupScratch.ClearAndTrim();
            return;
        }

        if (!_wgMap.TryGetMap(at.MapId, out var map))
            return;

        var now = _wgTiming.CurTime;
        if (now >= _wgRefileAt || now < _wgFiledAt || _wgNew.Count > WgMaxNew)
            WgRefile(now);

        // Factions are compared as bits: a set compare would hash every faction name of every member looked at.
        var onlyMask = only == null ? default : WgMaskOf(only);
        var reach = new Vector2(range, range);
        _wgGrids.Clear();
        _wgMap.FindGridsIntersecting(at.MapId, new Box2(at.Position - reach, at.Position + reach), ref _wgGrids, approx: true, includeMap: false);
        foreach (var grid in _wgGrids)
        {
            WgSearch(grid.Owner, at, range, result, only, onlyMask);
        }

        WgSearch(map.Value, at, range, result, only, onlyMask);

        foreach (var member in _wgNew)
        {
            if ((only == null || WgMatches(member, WgMaskOf(member.Comp.Factions), only, onlyMask))
                && WgInRange(member, at, range))
                result.Add(member);
        }
    }

    /// <summary>Adds the members filed on one grid or map that are in range now.</summary>
    private void WgSearch(EntityUid root, MapCoordinates at, float range, HashSet<Entity<NpcFactionMemberComponent>> result,
        HashSet<ProtoId<NpcFactionPrototype>>? only, WgFactionMask onlyMask)
    {
        if (!_wgRoots.TryGetValue(root, out var factions) || only != null && !factions.Shares(onlyMask))
            return;

        var centre = Vector2.Transform(at.Position, _xform.GetInvWorldMatrix(root));
        var extent = new Vector2(range + WgMoveSlack, range + WgMoveSlack);
        var min = WgCell(centre - extent);
        var max = WgCell(centre + extent);

        for (var x = min.X; x <= max.X; x++)
        for (var y = min.Y; y <= max.Y; y++)
        {
            if (!_wgCells.TryGetValue((root, new Vector2i(x, y)), out var cell)
                || only != null && !cell.Mask.Shares(onlyMask))
                continue;

            for (var i = 0; i < cell.Members.Count; i++)
            {
                var member = cell.Members[i];
                if ((only == null || WgMatches(member, cell.Masks[i], only, onlyMask))
                    && WgInRange(member, at, range, cell.Reach[i]))
                    result.Add(member);
            }
        }
    }

    private static Vector2i WgCell(Vector2 local)
    {
        return new Vector2i((int) MathF.Floor(local.X / WgCellSize), (int) MathF.Floor(local.Y / WgCellSize));
    }

    /// <summary>
    /// Whether a member is in range where it stands now. One in a container counts only in a member's keeping.
    /// <paramref name="reach"/> is how far its body reached from its centre when that was last read.
    /// </summary>
    private bool WgInRange(Entity<NpcFactionMemberComponent> member, MapCoordinates at, float range,
        float reach = WgBodyReach)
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
        // Its own body can't reach the range, so the bounds are not worth reading.
        else if (distance > (range + reach) * (range + reach))
            return false;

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
        _wgFilings++;
        _wgNew.Clear();

        foreach (var (key, cell) in _wgCells)
        {
            // Nobody stood here last time, so let the square go.
            if (cell.Members.Count == 0)
            {
                _wgCells.Remove(key);
                _wgSpareCells.Push(cell);
                continue;
            }

            cell.Members.Clear();
            cell.Reach.Clear();
            cell.Masks.Clear();
            cell.Mask = default;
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
            if (!_wgCells.TryGetValue(key, out var cell))
            {
                cell = _wgSpareCells.TryPop(out var spare) ? spare : new WgCellData();
                _wgCells[key] = cell;
            }

            // The place is read every time. The body and factions, which cost most of a filing, only in their turn.
            if (!comp.WgRead || ((uint) uid.Id + _wgFilings) % WgReadEvery == 0)
            {
                comp.WgRead = true;
                comp.WgReach = WgReach(uid, xform);
                comp.WgMask = WgMaskOf(comp.Factions);
            }

            cell.Members.Add((uid, comp));
            cell.Reach.Add(comp.WgReach);
            cell.Masks.Add(comp.WgMask);
            cell.Mask.Add(comp.WgMask);
        }

        _wgRoots.Clear();
        foreach (var (key, cell) in _wgCells)
        {
            if (cell.Members.Count == 0)
                continue;

            var factions = _wgRoots.GetValueOrDefault(key.Root);
            factions.Add(cell.Mask);
            _wgRoots[key.Root] = factions;
        }
    }

    /// <summary>How far a member's body reaches from its centre in any rotation. One in a container gets the most.</summary>
    private float WgReach(EntityUid uid, TransformComponent xform)
    {
        if (_wgContainers.IsEntityOrParentInContainer(uid, xform: xform))
            return WgBodyReach;

        var centre = _xform.GetWorldPosition(xform);
        var bounds = _lookup.GetWorldAABB(uid, xform);
        var far = Vector2.Max(Vector2.Abs(bounds.BottomLeft - centre), Vector2.Abs(bounds.TopRight - centre));
        return MathF.Min(far.Length(), WgBodyReach);
    }

    /// <summary>
    /// Whether a member with this mask belongs to one of the factions asked for. Only a faction past the mask's last
    /// bit, which shares that bit with every other such faction, is checked by name.
    /// </summary>
    private static bool WgMatches(Entity<NpcFactionMemberComponent> member, WgFactionMask mask,
        HashSet<ProtoId<NpcFactionPrototype>> only, WgFactionMask onlyMask)
    {
        if (mask.SharesBelowOverflow(onlyMask))
            return true;

        return mask.Shares(onlyMask) && member.Comp.Factions.Overlaps(only);
    }

    private WgFactionMask WgMaskOf(HashSet<ProtoId<NpcFactionPrototype>> factions)
    {
        var mask = default(WgFactionMask);
        foreach (var faction in factions)
        {
            if (!_wgFactionBits.TryGetValue(faction, out var bit))
            {
                bit = Math.Min(_wgFactionBits.Count, WgFactionMask.Overflow);
                _wgFactionBits[faction] = bit;
            }

            mask.Set(bit);
        }

        return mask;
    }

    /// <summary>The members filed in one square, how far each one's body reaches, and their factions.</summary>
    private sealed class WgCellData
    {
        public readonly List<Entity<NpcFactionMemberComponent>> Members = new();
        public readonly List<float> Reach = new();
        public readonly List<WgFactionMask> Masks = new();

        /// <summary>Every faction any member belongs to.</summary>
        public WgFactionMask Mask;
    }

    /// <summary>
    /// To be called by code that gives a member the very set of factions another holds, so searches go by it at once
    /// and see later changes to the set on both.
    /// </summary>
    public void WgFactionsShared(Entity<NpcFactionMemberComponent> ent, Entity<NpcFactionMemberComponent> with)
    {
        _wgSharing.RemoveWhere(member => member.Comp.Deleted);
        _wgSharing.Add(ent);
        _wgSharing.Add(with);
        WgReadAgain(ent);
    }

    /// <summary>Lets searches see a member that started or changed factions, and those who share its factions.</summary>
    private void WgMemberStarted(Entity<NpcFactionMemberComponent> ent)
    {
        WgReadAgain(ent);
        foreach (var member in _wgSharing)
        {
            if (member.Owner != ent.Owner && !member.Comp.Deleted && ReferenceEquals(member.Comp.Factions, ent.Comp.Factions))
                WgReadAgain(member);
        }
    }

    /// <summary>
    /// Has the next filing read a member again after a change of factions nobody was told of, and those who share its
    /// factions.
    /// </summary>
    private void WgFactionsChanged(Entity<NpcFactionMemberComponent> ent)
    {
        ent.Comp.WgRead = false;
        foreach (var member in _wgSharing)
        {
            if (!member.Comp.Deleted && ReferenceEquals(member.Comp.Factions, ent.Comp.Factions))
                member.Comp.WgRead = false;
        }
    }

    /// <summary>Has every search look at a member until the next filing, which reads it again.</summary>
    private void WgReadAgain(Entity<NpcFactionMemberComponent> ent)
    {
        ent.Comp.WgRead = false;

        // Past the limit the next search files everyone again anyway.
        if (_wgIndexAge > TimeSpan.Zero && _wgNew.Count <= WgMaxNew)
            _wgNew.Add(ent);
    }
}
