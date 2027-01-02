using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.Server._WG.Shards;

/// <summary>What came of unpacking somebody.</summary>
public enum WGUnpacked : byte
{
    Here,

    /// <summary>There was no place for them in time. It can be tried again.</summary>
    NoPlace,

    /// <summary>Another server has them.</summary>
    Elsewhere,

    /// <summary>What was packed can't be read.</summary>
    Broken,
}

/// <summary>
/// One person with all they wear and carry, packed for another server and unpacked there. It is what a hub saves of a
/// person, in memory in place of a file. Works whether this server has zones or not.
/// </summary>
public sealed partial class WGShardSystem
{
    private sealed class Parcel(IEnumerator<NextTick> work, Action<EntityUid?> done)
    {
        public readonly IEnumerator<NextTick> Work = work;
        public readonly Action<EntityUid?> Done = done;
    }

    private readonly List<Parcel> _parcels = new();

    /// <summary>Packs somebody, who stays where they are. Throws if their body can't be written.</summary>
    /// <returns>Done when the bytes have been compressed and read back.</returns>
    public Task<byte[]> Pack(EntityUid body)
    {
        var serializer = new EntitySerializer(_dependencies, SaveOptions with { Category = FileCategory.Unknown });
        var things = new HashSet<EntityUid>();
        var lifted = new HashSet<EntityPrototype>();
        Include(serializer, body, things, lifted);
        if (!things.Contains(body))
            throw new InvalidOperationException($"{ToPrettyString(body)} is nobody who can be packed.");

        Prepare(things);
        NoteSleepers(things);
        Lift(lifted, true);
        serializer.ReserveYamlIds(things);
        Lift(lifted, false);

        var packed = new MemoryStream();
        var file = new WGShardWriter(packed);
        try
        {
            var slice = new Dictionary<string, SequenceDataNode>();
            foreach (var uid in things)
            {
                if (Take(serializer, uid, lifted) is { } thing)
                    slice.GetOrNew(MetaData(uid).EntityPrototype?.ID ?? "").Add(thing);
            }

            // On the way to another server nothing may be left out without a word.
            if (serializer.ErroringEntities.Count > 0)
                throw new InvalidOperationException($"{string.Join(", ", serializer.ErroringEntities.Select(uid => $"{ToPrettyString(uid)}"))} can't be packed.");

            HandOver(file, slice, new HashSet<EntityUid> { body });
            file.Finish(new MappingDataNode
            {
                { "meta", serializer.WriteMetadata() },
                { "maps", serializer.WriteIds(serializer.Maps) },
                { "grids", serializer.WriteIds(serializer.Grids) },
                { "orphans", serializer.WriteIds(serializer.Orphans) },
                { "nullspace", serializer.WriteIds(serializer.Nullspace) },
                { "tilemap", serializer.WriteTileMap() },
            }, new MappingDataNode());
        }
        catch
        {
            file.Dispose();
            throw;
        }

        return Bytes();

        async Task<byte[]> Bytes()
        {
            await file.Written;
            return packed.ToArray();
        }
    }

    /// <summary>Unpacks somebody over the next ticks. Nobody gets at them before they stand where they come out.</summary>
    /// <param name="where">Asked with their body once they are whole. Null if there is no place for them yet.</param>
    /// <param name="claim">Asked last, whether they belong here. Null if nobody else could have them.</param>
    /// <param name="patience">How long they wait for a place.</param>
    /// <param name="done">Gets what came of it. Unless they are here, nothing is left of them.</param>
    public void Unpack(byte[] data,
        string name,
        Func<EntityUid, EntityCoordinates?> where,
        Func<EntityUid, Task<bool>>? claim,
        TimeSpan patience,
        Action<WGUnpacked, EntityUid?> done)
    {
        var (end, body) = (WGUnpacked.Broken, (EntityUid?) null);
        _parcels.Add(new Parcel(UnpackSlowly(data, name, where, claim, patience, (how, made) => (end, body) = (how, made)).GetEnumerator(), _ => done(end, body)));
    }

    private IEnumerable<NextTick> UnpackSlowly(byte[] data,
        string name,
        Func<EntityUid, EntityCoordinates?> where,
        Func<EntityUid, Task<bool>>? claim,
        TimeSpan patience,
        Action<WGUnpacked, EntityUid?> ended)
    {        var cleaner = Cleaner();
        var reading = Task.Run(() =>
        {
            var read = WGShardWriter.Read(new MemoryStream(data));
            cleaner.Clean(read);
            return read;
        });
        while (!reading.IsCompleted)
        {
            yield return default;
        }

        var nodes = reading.GetAwaiter().GetResult();
        if (cleaner.LeftOut.Count > 0)
            Log.Warning($"The game doesn't have everything {name} carries. Left out: {string.Join(", ", cleaner.LeftOut.Select(left => $"{left.Value} {left.Key}"))}.");

        var load = _loader.BeginLoadEntities(nodes, name, LoadOptions, migrate: false);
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
            throw new InvalidOperationException("The engine refused what was packed.");

        var people = result.Orphans.Concat(result.NullspaceEntities).ToList();
        if (result.Maps.Count > 0 || people.Count != 1)
        {
            _loader.Delete(result);
            throw new InvalidOperationException($"There are {people.Count} bodies and {result.Maps.Count} maps in it.");
        }

        // Out of sight until they are whole.
        var hold = _maps.CreateMap();
        try
        {
            _maps.SetPaused(hold, true);
            _transform.SetCoordinates(people[0], new EntityCoordinates(hold, default));
            yield return default;
            foreach (var wait in Mend(hold))
            {
                yield return wait;
            }

            var body = people[0];
            var until = _timing.RealTime + patience;
            EntityCoordinates? place;
            while ((place = where(body)) == null)
            {
                if (_timing.RealTime >= until)
                {
                    ended(WGUnpacked.NoPlace, null);
                    yield break;
                }

                yield return default;
            }

            if (claim != null)
            {
                var asked = claim(body);
                while (!asked.IsCompleted)
                {
                    yield return default;
                }

                if (!asked.GetAwaiter().GetResult())
                {
                    ended(WGUnpacked.Elsewhere, null);
                    yield break;
                }

                // They are this server's now, so if that place is gone they wait for another, however long it takes.
                while (!place.Value.IsValid(EntityManager))
                {
                    yield return default;
                    place = where(body) ?? place;
                }
            }

            if (TryComp<WGShardSleeperComponent>(body, out var sleeper))
                sleeper.Settled = true;
            _transform.SetCoordinates(body, place.Value);
            ended(WGUnpacked.Here, body);
        }
        finally
        {
            if (!TerminatingOrDeleted(hold))
                QueueDel(hold);
        }
    }

    private WGShardCleaner Cleaner()
    {
        _migrations.WGTryGetMigrations(out var migrations);
        var aliases = _proto.EnumeratePrototypes<TileAliasPrototype>().ToDictionary(alias => alias.ID, alias => alias.Target);
        return new WGShardCleaner(_proto, _tiles, _components, migrations ?? new List<MappingDataNode>(), aliases);
    }

    private void RunParcels()
    {
        if (_parcels.Count == 0)
            return;

        _tick.Restart();
        foreach (var parcel in _parcels.ToList())
        {
            var over = false;
            try
            {
                over = !parcel.Work.MoveNext();
            }
            catch (Exception e)
            {
                over = true;
                Log.Error($"Somebody could not be unpacked: {e}");
            }

            if (over)
            {
                _parcels.Remove(parcel);
                parcel.Work.Dispose();
                parcel.Done(null);
            }

            if (Spent)
                break;
        }
    }
}
