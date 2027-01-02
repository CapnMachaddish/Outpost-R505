using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Shards.Gates;
using Content.Shared.Mind.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Map.Events;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.Server._WG.Shards;

/// <summary>The jobs themselves: making a zone, saving it, taking it out of memory and building it back.</summary>
public sealed partial class WGShardSystem
{
    /// <summary>Ticks to wait for loaded pipes to join up before their gas goes back in.</summary>
    private const int PipeTicks = 30;

    /// <summary>Stands in for what has been handed to the writer, so the serializer doesn't keep it.</summary>
    private static readonly MappingDataNode Handed = new();

    private static readonly SerializationOptions SaveOptions = SerializationOptions.Default with
    {
        // What a zone points at outside of itself doesn't come along.
        MissingEntityBehaviour = MissingEntityBehaviour.Ignore,
        LogAutoInclude = null,
        ErrorOnOrphan = false,
        Category = FileCategory.Map,

        // One broken thing costs itself and what is in it, with an error in the log, and not the whole zone.
        EntityExceptionBehaviour = EntityExceptionBehaviour.IgnoreEntityAndChildren,
    };

    private static readonly DeserializationOptions LoadOptions = DeserializationOptions.Default with
    {
        PauseMaps = true,

        // People remember places in zones they came from, and those aren't in this file.
        LogInvalidEntities = false,
    };

    private WGShardSource Source(WGShard shard) => _proto.Index(shard.Kind).Source;

    private IEnumerable<NextTick> Make(WGShard shard)
    {
        var cost = Count(shard, WGShardPhase.Make);
        SetState(shard, WGShardState.Building);
        foreach (var made in Source(shard).Make(EntityManager, shard.Seed, HalfSize(shard)))
        {
            shard.Map = made;
            if (Spent)
                yield return default;
        }

        if (shard.Map is not { } map)
            throw new InvalidOperationException("Its source made no map.");

        EnsureComp<WGShardComponent>(map).Id = shard.Id;
        yield return default;

        Resume(shard, map);
        Log.Info($"Made {shard}: {cost}");
    }

    /// <summary>
    /// Has the ground of a zone made anew, with other gates and a new note. It is saved before and after, so a server that dies
    /// meanwhile has it as it was or as it is then. False if somebody is in it or something is being done to it.
    /// </summary>
    /// <param name="note">Makes the new note out of the one there is. Asked again at the end, as somebody may have noted something meanwhile.</param>
    public bool Renew(WGShard shard, int number, Func<string, string> note)
    {
        if (!IsOpen(shard) || shard.Busy || shard.Goal != WGShardGoal.Awake || Keeps(shard) != WGShardKeep.Everything || IsInhabited(shard.Map!.Value))
            return false;

        Start(shard, MakeAnew(shard, number, note));
        return true;
    }

    [Dependency] private WGGateSystem _gates = default!;

    private IEnumerable<NextTick> MakeAnew(WGShard shard, int number, Func<string, string> note)
    {
        var map = shard.Map!.Value;
        _maps.SetPaused(map, true);
        SetState(shard, WGShardState.Blinking);
        foreach (var wait in Save(shard, map))
        {
            yield return wait;
        }

        // From here on the map is in pieces. If anything goes wrong, the file that was just written is what there is.
        var cost = Count(shard, WGShardPhase.Make);
        SetState(shard, WGShardState.Building);
        foreach (var _ in Source(shard).Renew(EntityManager, map, shard.Seed, HalfOf(map, shard), number, note(shard.Note)))
        {
            if (Spent)
                yield return default;
        }

        _gates.Renumber(map, number);
        Resume(shard, map);
        Log.Info($"Made the ground of {shard} anew for the {number}. time: {cost}");

        // The note goes with the new file, and not with the one before it.
        shard.Note = note(shard.Note);
        foreach (var wait in BlinkOnce(shard))
        {
            yield return wait;
        }
    }

    /// <summary>Tiles from the middle to the edge of a zone that is there. The setting may have changed since it was made.</summary>
    private int HalfOf(EntityUid map, WGShard shard)
    {
        return CompOrNull<WGGatesComponent>(map) is { Half: > 0 } gates ? gates.Half : HalfSize(shard);
    }

    private IEnumerable<NextTick> BlinkOnce(WGShard shard)
    {
        var map = shard.Map!.Value;
        _maps.SetPaused(map, true);
        SetState(shard, WGShardState.Blinking);
        foreach (var wait in Save(shard, map))
        {
            yield return wait;
        }

        Resume(shard, map);
    }

    /// <param name="returning">Whether it is loaded again right after, so that being wanted awake is no reason to stay.</param>
    private IEnumerable<NextTick> Leave(WGShard shard, bool returning = false)
    {
        var map = shard.Map!.Value;
        _maps.SetPaused(map, true);
        SetState(shard, WGShardState.Leaving);
        foreach (var wait in Save(shard, map))
        {
            yield return wait;
        }

        // Somebody wants it after all, or got in by other means than a door.
        if (shard.Goal != WGShardGoal.Gone && (IsInhabited(map) || !returning && shard.Goal == WGShardGoal.Awake))
        {
            shard.Goal = WGShardGoal.Awake;
            Resume(shard, map);
            yield break;
        }

        foreach (var wait in Empty(shard, map))
        {
            yield return wait;
        }

        Untie(shard);
        SetState(shard, WGShardState.Stored);
    }

    /// <summary>How long a zone to be deleted waits after it could not be saved with those it is tied to.</summary>
    private static readonly TimeSpan PartEvery = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Whether somebody may have gone elsewhere since a zone's last save, whom only its own file has. It can't be deleted
    /// before it is saved with where they went.
    /// </summary>
    private static bool HasToPart(WGShard shard) => shard is { Tied.Count: > 0, File: not null, Parted: false, Emptying: false, Map: not null };

    private IEnumerable<NextTick> Remove(WGShard shard)
    {
        // Should this fail, it stays for another try. Whoever leaves while the rows are changed makes a new tie, and that needs
        // another save.
        while (HasToPart(shard))
        {
            var map = shard.Map!.Value;
            shard.PartAgain = _timing.CurTime + PartEvery;
            _maps.SetPaused(map, true);
            SetState(shard, WGShardState.Leaving);
            foreach (var wait in Save(shard, map))
            {
                yield return wait;
            }
        }

        shard.Parted = true;
        SetState(shard, WGShardState.Leaving);
        foreach (var wait in Empty(shard, shard.Map!.Value))
        {
            yield return wait;
        }
    }

    /// <summary>Writes one of the zones of a joint save to a file that doesn't count yet. The zone stands still already.</summary>
    /// <param name="leader">The zone whose job does it.</param>
    private IEnumerable<NextTick> Write(WGShard leader, WGShard shard, EntityUid map, WGJointSave joint)
    {
        yield return default;
        leader.Current = Count(shard, WGShardPhase.Save);

        // Of a place that is made anew the next time, only the people.
        var whole = Keeps(shard) == WGShardKeep.Everything;
        var ground = whole ? Grids(map) : new List<EntityUid>();

        // Notes of a save that failed would put the same gas in twice.
        foreach (var grid in ground)
        {
            _reinit.ForgetPipeGas(grid);
            _reinit.StorePipeGas(grid);
        }

        var roots = whole ? new HashSet<EntityUid> { map } : PeopleIn(map);
        if (whole)
            RaiseLocalEvent(new BeforeSerializationEvent(roots, new HashSet<MapId> { Transform(map).MapID }, FileCategory.Map));
        yield return default;

        var serializer = new EntitySerializer(_dependencies, whole ? SaveOptions : SaveOptions with { Category = FileCategory.Unknown });
        var things = new HashSet<EntityUid>();
        var lifted = new HashSet<EntityPrototype>();
        foreach (var root in roots)
        {
            Include(serializer, root, things, lifted);
        }

        Prepare(things);
        var sleepers = NoteSleepers(things);
        Lift(lifted, true);
        serializer.ReserveYamlIds(things);
        Lift(lifted, false);
        yield return default;

        var file = _store.Write(shard.Id, out var name);
        var made = new WGNewFile(shard, name, file, sleepers, things.Count - (whole ? 1 : 0));
        joint.Files.Add(made);
        var slice = new Dictionary<string, SequenceDataNode>();
        foreach (var uid in things)
        {
            if (Take(serializer, uid, lifted) is { } thing)
            {
                if (uid == map)
                    TakeOutPause(thing);
                slice.GetOrNew(MetaData(uid).EntityPrototype?.ID ?? "").Add(thing);
            }

            if (!Spent)
                continue;

            HandOver(file, slice, roots);
            yield return default;
        }

        HandOver(file, slice, roots);
        if (serializer.ErroringEntities.Contains(map))
            throw new InvalidOperationException("Its ground could not be written.");

        // A thing that can't be written is left out. Somebody's body never is: the zone rather stays as it is.
        foreach (var uid in serializer.ErroringEntities)
        {
            if (HasComp<WGShardSleeperComponent>(uid))
                throw new InvalidOperationException($"{ToPrettyString(uid)} could not be written.");
        }

        foreach (var grid in ground)
        {
            _reinit.ForgetPipeGas(grid);
        }

        yield return default;

        file.Finish(new MappingDataNode
        {
            { "meta", serializer.WriteMetadata() },
            { "maps", serializer.WriteIds(serializer.Maps) },
            { "grids", serializer.WriteIds(serializer.Grids) },
            { "orphans", serializer.WriteIds(serializer.Orphans) },
            { "nullspace", serializer.WriteIds(serializer.Nullspace) },
            { "tilemap", serializer.WriteTileMap() },
        }, new MappingDataNode
        {
            { "kind", new ValueDataNode(shard.Kind) },
            { "seed", new ValueDataNode($"{shard.Seed}") },
        });
        yield return default;
    }

    /// <summary>The ground of a zone and every other grid that stands on it, such as a ship.</summary>
    private List<EntityUid> Grids(EntityUid map)
    {
        var grids = new List<EntityUid> { map };
        var children = Transform(map).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<MapGridComponent>(child))
                grids.Add(child);
        }

        return grids;
    }


    /// <summary>Has one thing written and takes the result away from the serializer. Null if it is gone or broken.</summary>
    private MappingDataNode? Take(EntitySerializer serializer, EntityUid uid, HashSet<EntityPrototype> lifted)
    {
        if (TerminatingOrDeleted(uid) || serializer.ErroringEntities.Contains(uid))
            return null;

        Lift(lifted, true);
        try
        {
            SerializeWhatCanBe(serializer, uid);
        }
        finally
        {
            Lift(lifted, false);
        }

        if (!serializer.YamlUidMap.TryGetValue(uid, out var id) || !serializer.EntityData.TryGetValue(id, out var data))
            return null;

        serializer.EntityData[id] = (uid, Handed);
        data.Node.Remove("paused");

        // The mind stays behind, and its place in the file would read as a mind that is nowhere.
        if (HasComp<MindContainerComponent>(uid))
            WGShardCleaner.Part(data.Node, "MindContainer")?.Remove("mind");
        return data.Node;
    }

    /// <summary>
    /// Takes the pause out of the file. A load ends by unpausing everything it made and then pausing the map if asked, and
    /// that does nothing to a map whose file already says it is paused: the zone would run before the loader is done.
    /// </summary>
    private static void TakeOutPause(MappingDataNode map)
    {
        WGShardCleaner.Part(map, "Map")?.Remove("mapPaused");
    }

    /// <summary>Gives the writer what was serialized in this tick, once those who look over saved files have seen it.</summary>
    private void HandOver(WGShardWriter file, Dictionary<string, SequenceDataNode> slice, HashSet<EntityUid> roots)
    {
        if (slice.Count == 0)
            return;

        var groups = new SequenceDataNode();
        foreach (var (proto, things) in slice)
        {
            groups.Add(new MappingDataNode { { "proto", new ValueDataNode(proto) }, { "entities", things } });
        }

        slice.Clear();
        RaiseLocalEvent(new AfterSerializationEvent(roots, new MappingDataNode { { "entities", groups } }, FileCategory.Map));
        file.Add(groups);
    }

    /// <summary>Takes a zone out of memory. Its file is all there is of it from here on.</summary>
    private IEnumerable<NextTick> Empty(WGShard shard, EntityUid map)
    {
        yield return default;
        var cost = Count(shard, WGShardPhase.Delete);
        shard.Emptying = true;

        // Whoever has left the server is on disk with the zone. In one that is deleted they are sent out like the rest.
        if (shard.Goal != WGShardGoal.Gone)
            SendToSleep(map);
        Evacuate(map, shard.Goal == WGShardGoal.Gone);
        yield return default;

        // Again after every wait, as a ghost can get in by itself meanwhile.
        Evacuate(map, shard.Goal == WGShardGoal.Gone);
        var things = new List<EntityUid>();
        var children = Transform(map).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            things.Add(child);
        }

        foreach (var thing in things)
        {
            if (!TerminatingOrDeleted(thing))
                Del(thing);

            if (!Spent)
                continue;

            yield return default;
            Evacuate(map, shard.Goal == WGShardGoal.Gone);
        }

        Del(map);
        shard.Map = null;
        shard.Emptying = false;
        Log.Debug($"Took {shard} out of memory: {cost}");
    }

    /// <summary>
    /// Sends whoever is on a map to where ghosts start, so they aren't deleted with it: those at the keys, and bodies
    /// somebody will come back to.
    /// </summary>
    /// <param name="sleepers">Whether those who sleep in the zone go as well, because no file will have them.</param>
    private void Evacuate(EntityUid map, bool sleepers)
    {
        // Nobody is sent to a map that stands still, so not back here either.
        _maps.SetPaused(map, true);
        var there = new HashSet<EntityUid>();
        var players = AllEntityQuery<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == map)
                there.Add(uid);
        }

        var minds = AllEntityQuery<MindContainerComponent, TransformComponent>();
        while (minds.MoveNext(out var uid, out var mind, out var xform))
        {
            if (mind.HasMind && xform.MapUid == map)
                there.Add(uid);
        }

        var asleep = AllEntityQuery<WGShardSleeperComponent, TransformComponent>();
        while (sleepers && asleep.MoveNext(out var uid, out var sleeper, out var xform))
        {
            if (xform.MapUid == map && sleeper.User != Guid.Empty)
                there.Add(uid);
        }

        foreach (var uid in there)
        {
            _transform.SetCoordinates(uid, _ticker.GetObserverSpawnPoint());
        }
    }

    private IEnumerable<NextTick> Load(WGShard shard)
    {
        yield return default;
        var cost = Count(shard, WGShardPhase.Load);
        SetState(shard, WGShardState.Building);
        _migrations.WGTryGetMigrations(out var migrations);
        var aliases = _proto.EnumeratePrototypes<TileAliasPrototype>().ToDictionary(alias => alias.ID, alias => alias.Target);
        var cleaner = new WGShardCleaner(_proto, _tiles, _components, migrations ?? new List<MappingDataNode>(), aliases);
        var saved = _store.Read(shard.Id, shard.File!);
        var reading = Task.Run(() =>
        {
            var read = WGShardWriter.Read(saved);
            cleaner.Clean(read);
            return read;
        });
        while (!reading.IsCompleted)
        {
            yield return default;
        }

        var data = reading.GetAwaiter().GetResult();
        if (cleaner.LeftOut.Count > 0)
            Log.Warning($"The game no longer has everything in {shard}. Left out: {string.Join(", ", cleaner.LeftOut.Select(left => $"{left.Value} {left.Key}"))}.");

        // The cleaner has renamed what was renamed. The engine's own way would also bring in what a holiday puts in the
        // place of ordinary things, and a zone saved on that day would keep it for good.
        var load = _loader.BeginLoadEntities(data, shard.ToString(), LoadOptions, migrate: false);
        try
        {
            while (!_loader.StepLoad(load, Left))
            {
                yield return default;
            }
        }
        finally
        {
            _loader.AbortLoad(load);
        }

        if (load.State != StagedLoadState.Done || load.Result is not { } result)
            throw new InvalidOperationException("The engine refused its file.");

        var whole = Keeps(shard) == WGShardKeep.Everything;
        if (result.Maps.Count != (whole ? 1 : 0))
        {
            _loader.Delete(result);
            throw new InvalidOperationException($"Its file holds {result.Maps.Count} maps.");
        }

        var map = whole ? result.Maps.Single().Owner : _maps.CreateMap();
        shard.Map = map;
        shard.Things = load.Entities - (whole ? 1 : 0);
        if (!whole)
        {
            _maps.SetPaused(map, true);
            foreach (var person in result.Orphans.Concat(result.NullspaceEntities).ToList())
            {
                _transform.SetCoordinates(person, new EntityCoordinates(map, default));
            }
        }

        EnsureComp<WGShardComponent>(map).Id = shard.Id;
        yield return default;

        Source(shard).Dress(EntityManager, map);
        yield return default;

        foreach (var wait in Mend(map))
        {
            yield return wait;
        }

        var grids = whole ? Grids(map) : new List<EntityUid>();
        foreach (var grid in grids)
        {
            _reinit.ReinitLoadedShip(grid);
        }

        yield return default;

        for (var tick = 0;; tick++)
        {
            grids.RemoveAll(grid => TerminatingOrDeleted(grid) || _reinit.RestorePipeGas(grid));
            if (grids.Count == 0)
                break;

            if (tick == PipeTicks)
            {
                Log.Error($"Some pipes in {shard} never joined up, so their gas is lost.");
                break;
            }

            yield return default;
        }

        TakeInSleepers(shard, map);
        Resume(shard, map);
        Log.Debug($"Loaded {shard}, {shard.Things} things: {cost}");
    }
}
