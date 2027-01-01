using Content.Shared.Clothing.Components;
using Content.Shared.DeviceLinking;
using Content.Shared.Storage;
using Robust.Shared.EntitySerialization;
using Robust.Shared.IoC;

namespace Content.Server._NF.Shipyard.Systems;

public sealed partial class ShipyardSystem
{
    [Dependency] private IDependencyCollection _wgDependencies = default!;
    [Dependency] private Content.Server._WG.Shipyard.WGHullRetireSystem _wgHullRetire = default!;

    /// <summary>
    /// Takes off any component aboard a sold hull that won't save, so one bad component doesn't lose the whole copy. The
    /// hull is about to be deleted either way. Skipping the entity instead leaves its children pointing at nothing, and
    /// the copy then fails to load.
    /// </summary>
    public void WGStripUnsavable(EntityUid grid, SerializationOptions options)
    {
        var probeOptions = options with { ErrorOnOrphan = false };
        var order = new List<EntityUid> { grid };
        for (var i = 0; i < order.Count; i++)
        {
            var children = Transform(order[i]).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                order.Add(child);
            }
        }

        // Every id is reserved first, as a real save does: an entity not reached yet would otherwise be written as
        // "invalid", and two such keys in one dictionary throw and strip a healthy component.
        var probe = new EntitySerializer(_wgDependencies, probeOptions);
        var savable = new HashSet<EntityUid>();
        foreach (var uid in order)
        {
            if (probe.IsSerializable(uid))
                savable.Add(uid);
        }

        EntitySerializer Fresh()
        {
            var fresh = new EntitySerializer(_wgDependencies, probeOptions);
            fresh.ReserveYamlIds(savable);
            return fresh;
        }

        var serializer = Fresh();
        foreach (var uid in order)
        {
            // Taking a component off can delete what it held.
            if (!savable.Contains(uid) || TerminatingOrDeleted(uid))
                continue;

            // A few bad components on one entity at most; past that, leave it to the final save to fail.
            for (var attempt = 0; attempt < 8; attempt++)
            {
                try
                {
                    serializer.SerializeEntity(uid);
                    break;
                }
                catch (Exception e)
                {
                    var name = serializer.CurrentComponent;
                    serializer = Fresh();
                    if (name == null || !_wgComponentFactory.TryGetRegistration(name, out var registration) ||
                        !TryComp(uid, registration.Type, out var bad))
                    {
                        Log.Warning($"Could not tell what stops {ToPrettyString(uid)} saving: {e.Message}");
                        break;
                    }

                    Log.Warning($"Copying a sold ship without {name} on {ToPrettyString(uid)}, which won't save: {e.Message}");
                    RemComp(uid, bad);
                }
            }
        }
    }

    /// <summary>
    /// Drops entries keyed by entities the copy won't hold. The serializer writes each such key as "invalid", so two in
    /// one dictionary fail the whole save with a duplicate key. Only for a hull about to be deleted.
    /// </summary>
    public void WGPruneDeadKeys(EntityUid grid)
    {
        var saved = new HashSet<EntityUid>();
        var pending = new Queue<EntityUid>();
        pending.Enqueue(grid);
        while (pending.TryDequeue(out var uid))
        {
            if (MetaData(uid).EntityPrototype?.MapSavable == false)
                continue;

            saved.Add(uid);
            var children = Transform(uid).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                pending.Enqueue(child);
            }
        }

        foreach (var uid in saved)
        {
            if (TryComp<StorageComponent>(uid, out var storage))
                WGPruneKeys(storage.StoredItems, saved);

            if (TryComp<DeviceLinkSourceComponent>(uid, out var source))
            {
                var ports = source.LinkedPorts;
                WGPruneKeys(ports, saved);
            }

            if (TryComp<ToggleableClothingComponent>(uid, out var clothing))
            {
                var pieces = clothing.ClothingUids;
                WGPruneKeys(pieces, saved);
            }
        }
    }

    private static void WGPruneKeys<T>(Dictionary<EntityUid, T> entries, HashSet<EntityUid> saved)
    {
        foreach (var key in entries.Keys)
        {
            if (!saved.Contains(key))
                entries.Remove(key);
        }
    }
}
