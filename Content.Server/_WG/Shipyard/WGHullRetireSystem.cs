using System.Diagnostics;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.ColdStorage;
using Content.Server.Shuttles.Systems;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization;
using Robust.Shared.Map;
using Robust.Shared.Map.Events;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Shipyard;

/// <summary>
/// Copies and deletes a sold hull a few milliseconds per tick, since doing it at once stalled the server for most of a
/// second. The hull waits on a paused map, which keeps it still between ticks and out of everyone's sight.
/// </summary>
public sealed partial class WGHullRetireSystem : EntitySystem
{
    [Dependency] private IDependencyCollection _dependencies = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ShipyardSystem _shipyard = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;

    /// <summary>Held until the hull is deleted.</summary>
    private const string StasisPin = "hull-retire";

    private const double TickBudgetMs = 4;

    /// <summary>Space between parked hulls, so they can't overlap.</summary>
    private const float ParkSpacing = 2000f;

    private readonly Queue<RetiringHull> _hulls = new();
    private readonly Stopwatch _timer = new();
    private EntityUid? _parkMap;
    private float _parkOffset;

    /// <summary>
    /// The last hull finished, for logs and tests: time spent, ticks taken, the longest tick, how often the copy started
    /// over for deleted entities and whether it stripped what wouldn't save.
    /// </summary>
    public (string Name, double CopyMs, int CopyTicks, double DeleteMs, int DeleteTicks, double WorstMs, int Restarts, bool Stripped) Last { get; private set; }

    private sealed class RetiringHull
    {
        public EntityUid Grid;
        public string Name = string.Empty;
        public HullCopy? Copy;
        public List<EntityUid>? Children;
        public int NextChild;
        public double CopyMs;
        public int CopyTicks;
        public double DeleteMs;
        public int DeleteTicks;
        public double WorstMs;

        // The steps that can't be cut short, so the log can say which one a long tick was.
        public double BeginMs;
        public double FinishMs;
        public double WorstEntityMs;
        public string WorstEntity = string.Empty;
    }

    private sealed class HullCopy
    {
        public readonly TaskCompletionSource<string?> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<EntityUid> Carry = new();
        public EntitySerializer? Serializer;
        public HashSet<EntityUid> Roots = new();
        public List<EntityUid> Entities = new();
        public int Next;
        public bool Retried;

        /// <summary>Times the copy started over because something aboard was deleted mid-copy.</summary>
        public int Restarts;
    }

    /// <summary>Most times a copy starts over for entities deleted mid-copy before it is left to the strip and retry.</summary>
    private const int MaxRestarts = 3;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <summary>Whether a hull was sold and is waiting to be taken apart, so it can't be sold again.</summary>
    public bool IsRetiring(EntityUid grid)
    {
        foreach (var hull in _hulls)
        {
            if (hull.Grid == grid)
                return true;
        }

        return false;
    }

    /// <summary>Parks the hull, and deletes it once any copy of it is done.</summary>
    public void Retire(EntityUid grid)
    {
        GetOrPark(grid);
    }

    /// <summary>
    /// Retires the hull and copies it first. The task gives its YAML, or null if the copy failed.
    /// </summary>
    public Task<string?> RetireWithCopy(EntityUid grid, List<EntityUid> carry)
    {
        var hull = GetOrPark(grid);
        hull.Copy ??= new HullCopy { Carry = carry };
        return hull.Copy.Result.Task;
    }

    /// <summary>For tests: the entities a copy in progress has yet to write, in order, or none if it isn't copying.</summary>
    internal IReadOnlyList<EntityUid> Unwritten(EntityUid grid)
    {
        foreach (var hull in _hulls)
        {
            if (hull.Grid == grid && hull.Copy is { Serializer: not null, Next: >= 0 } copy)
                return copy.Entities.GetRange(copy.Next, copy.Entities.Count - copy.Next);
        }

        return Array.Empty<EntityUid>();
    }

    private RetiringHull GetOrPark(EntityUid grid)
    {
        foreach (var existing in _hulls)
        {
            if (existing.Grid == grid)
                return existing;
        }

        var hull = new RetiringHull { Grid = grid, Name = ToPrettyString(grid).ToString() };
        _stasis.Pin(grid, StasisPin);
        Park(grid);
        _hulls.Enqueue(hull);
        return hull;
    }

    private void Park(EntityUid grid)
    {
        _docking.UndockDocks(grid);
        KeepPlayersBehind(grid);

        if (!Exists(_parkMap))
        {
            _parkMap = _maps.CreateMap(out var mapId);
            _maps.SetPaused(mapId, true);
            _parkOffset = 0;
        }

        _parkOffset += ParkSpacing;
        _transform.SetCoordinates(grid, new EntityCoordinates(_parkMap.Value, new Vector2(_parkOffset, 0f)));
    }

    /// <summary>Ghosts can drift over a hull being sold; they stay where they are when it goes.</summary>
    private void KeepPlayersBehind(EntityUid grid)
    {
        if (Transform(grid).MapUid is not { } map)
            return;

        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is not { } player
                || Transform(player).GridUid != grid
                || _containers.IsEntityOrParentInContainer(player))
            {
                continue;
            }

            var position = _transform.GetWorldPosition(player);
            _transform.SetCoordinates(player, new EntityCoordinates(map, position));
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_hulls.Count == 0)
            return;

        _timer.Restart();
        while (_timer.Elapsed.TotalMilliseconds < TickBudgetMs && _hulls.TryPeek(out var hull))
        {
            if (Deleted(hull.Grid))
            {
                hull.Copy?.Result.TrySetResult(null);
                _hulls.Dequeue();
                continue;
            }

            if (hull.Copy is { Next: >= 0 } copy)
            {
                var start = _timer.Elapsed.TotalMilliseconds;
                CopySlice(hull, copy);
                var spent = _timer.Elapsed.TotalMilliseconds - start;
                hull.CopyMs += spent;
                hull.CopyTicks++;
                hull.WorstMs = Math.Max(hull.WorstMs, spent);

                if (copy.Next >= 0)
                    continue;
            }

            var deleteStart = _timer.Elapsed.TotalMilliseconds;
            var deleted = DeleteSlice(hull);
            var deleteSpent = _timer.Elapsed.TotalMilliseconds - deleteStart;
            hull.DeleteMs += deleteSpent;
            hull.DeleteTicks++;
            hull.WorstMs = Math.Max(hull.WorstMs, deleteSpent);

            if (!deleted)
                continue;

            _hulls.Dequeue();
            Last = (hull.Name, hull.CopyMs, hull.CopyTicks, hull.DeleteMs, hull.DeleteTicks, hull.WorstMs,
                hull.Copy?.Restarts ?? 0, hull.Copy?.Retried ?? false);
            Log.Info($"Retired {hull.Name}: copy {hull.CopyMs:0} ms over {hull.CopyTicks} ticks, delete {hull.DeleteMs:0} ms over {hull.DeleteTicks} ticks, longest {hull.WorstMs:0} ms (copy start {hull.BeginMs:0}, copy end {hull.FinishMs:0}, slowest entity {hull.WorstEntityMs:0} {hull.WorstEntity}).");
        }
    }

    /// <summary>Serialises entities until the tick's budget is gone. Sets <see cref="HullCopy.Next"/> to -1 when finished.</summary>
    private void CopySlice(RetiringHull hull, HullCopy copy)
    {
        var lifted = LiftCarried(copy);
        try
        {
            if (copy.Serializer == null)
            {
                var begin = _timer.Elapsed.TotalMilliseconds;
                copy.Serializer = BeginCopy(hull, copy);
                hull.BeginMs = Math.Max(hull.BeginMs, _timer.Elapsed.TotalMilliseconds - begin);
            }

            while (copy.Next < copy.Entities.Count)
            {
                if (_timer.Elapsed.TotalMilliseconds >= TickBudgetMs)
                    return;

                // The copy spans ticks; an entity deleted before its turn can't be written, and whatever pointed at it
                // would save as "invalid". Start over, collecting the hull again without it. One deleted after it was
                // written isn't noticed and stays in the copy as it was then.
                if (TerminatingOrDeleted(copy.Entities[copy.Next]))
                {
                    // Its components were fine, so stripping would only lose them; a hull that keeps changing fails instead.
                    if (copy.Restarts >= MaxRestarts)
                    {
                        Log.Error($"Failed to copy {hull.Name} for resale: entities aboard were deleted mid-copy {copy.Restarts + 1} times.");
                        Fail(copy);
                        return;
                    }

                    copy.Restarts++;
                    copy.Serializer = null;
                    copy.Next = 0;
                    return;
                }

                var start = _timer.Elapsed.TotalMilliseconds;
                copy.Serializer.SerializeEntity(copy.Entities[copy.Next]);
                var spent = _timer.Elapsed.TotalMilliseconds - start;
                if (spent > hull.WorstEntityMs)
                {
                    hull.WorstEntityMs = spent;
                    hull.WorstEntity = Prototype(copy.Entities[copy.Next])?.ID ?? "grid";
                }

                copy.Next++;
            }

            var finish = _timer.Elapsed.TotalMilliseconds;
            FinishCopy(hull, copy);
            hull.FinishMs = _timer.Elapsed.TotalMilliseconds - finish;
        }
        catch (Exception e)
        {
            // Stripping is for components that won't save, not for an entity that went while it was being written.
            if (copy.Retried || (copy.Next < copy.Entities.Count && TerminatingOrDeleted(copy.Entities[copy.Next])))
            {
                Log.Error($"Failed to copy {hull.Name} for resale: {e}");
                Fail(copy);
                return;
            }

            // One bad component shouldn't lose the ship: take off what won't save and start over.
            Log.Warning($"Copying {hull.Name} for resale failed, so looking for what won't save: {e.Message}");
            copy.Retried = true;
            copy.Serializer = null;
            copy.Next = 0;
            _shipyard.WGStripUnsavable(hull.Grid, CopyOptions());
        }
        finally
        {
            foreach (var proto in lifted)
            {
                proto.MapSavable = false;
            }
        }
    }

    private static void Fail(HullCopy copy)
    {
        copy.Result.TrySetResult(null);
        copy.Next = -1;
    }

    private EntitySerializer BeginCopy(RetiringHull hull, HullCopy copy)
    {
        // The event can add entities to save, such as a grid's chunk entities, and its handlers can delete some, so
        // dead keys are pruned after it.
        copy.Roots = new HashSet<EntityUid> { hull.Grid };
        var maps = new HashSet<MapId> { Transform(hull.Grid).MapID };
        RaiseLocalEvent(new BeforeSerializationEvent(copy.Roots, maps, FileCategory.Grid));
        var copying = new WGHullCopyEvent(hull.Grid);
        RaiseLocalEvent(ref copying);
        _shipyard.WGPruneDeadKeys(hull.Grid);

        var serializer = new EntitySerializer(_dependencies, CopyOptions());
        var entities = new HashSet<EntityUid>();
        foreach (var root in copy.Roots)
        {
            Include(serializer, root, entities);
        }

        copy.Entities = new List<EntityUid>(entities);
        serializer.ReserveYamlIds(entities);
        return serializer;
    }

    private void Include(EntitySerializer serializer, EntityUid uid, HashSet<EntityUid> entities)
    {
        if (!serializer.IsSerializable(uid))
            return;

        entities.Add(uid);
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            Include(serializer, child, entities);
        }
    }

    private void FinishCopy(RetiringHull hull, HullCopy copy)
    {
        var serializer = copy.Serializer!;

        // Only the parked hull is paused. The copy would otherwise load frozen.
        foreach (var (_, entity) in serializer.EntityData)
        {
            entity.Node.Remove("paused");
        }

        var node = serializer.Write();
        var category = serializer.GetCategory();
        RaiseLocalEvent(new AfterSerializationEvent(copy.Roots, node, category));

        if (category != FileCategory.Grid)
            throw new InvalidOperationException($"Saved as {category}, not as a grid.");

        var name = hull.Name;
        var result = copy.Result;
        Task.Run(() => result.TrySetResult(_shipyard.WGWriteCopy(node, name)));
        copy.Next = -1;
    }

    /// <summary>Deletes the hull's contents until the tick's budget is gone, then the hull. True when it's gone.</summary>
    private bool DeleteSlice(RetiringHull hull)
    {
        if (hull.Children == null)
        {
            hull.Children = new List<EntityUid>();
            var children = Transform(hull.Grid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                hull.Children.Add(child);
            }
        }

        while (hull.NextChild < hull.Children.Count)
        {
            if (_timer.Elapsed.TotalMilliseconds >= TickBudgetMs)
                return false;

            var child = hull.Children[hull.NextChild++];
            if (!Deleted(child))
                Del(child);
        }

        Del(hull.Grid);
        return true;
    }

    /// <summary>Makes carried prototypes savable for one tick. Other saves can run between ticks and must not include them.</summary>
    private List<EntityPrototype> LiftCarried(HullCopy copy)
    {
        var lifted = new List<EntityPrototype>();
        foreach (var uid in copy.Carry)
        {
            if (!TryComp(uid, out MetaDataComponent? meta) || meta.EntityPrototype is not { MapSavable: false } proto)
                continue;

            proto.MapSavable = true;
            lifted.Add(proto);
        }

        return lifted;
    }

    private static SerializationOptions CopyOptions()
    {
        // Ignore: a docked ship points at the station's docks, and none of that comes with it.
        // No orphan error: the hull's map is left out on purpose.
        return SerializationOptions.Default with
        {
            MissingEntityBehaviour = MissingEntityBehaviour.Ignore,
            LogAutoInclude = null,
            Category = FileCategory.Grid,
            ErrorOnOrphan = false,
        };
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        foreach (var hull in _hulls)
        {
            hull.Copy?.Result.TrySetResult(null);
        }

        _hulls.Clear();
        _parkMap = null;
    }
}
