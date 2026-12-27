using Content.Shared.Clothing.Components;
using Robust.Shared.Containers;

namespace Content.Shared.Clothing.EntitySystems;

// Restores the hood or helmet a loaded suit lost, kept out of the upstream file.
public sealed partial class ToggleableClothingSystem
{
    private readonly List<EntityUid> _wgStarted = new();

    private void InitializeRepair()
    {
        SubscribeLocalEvent<ToggleableClothingComponent, ComponentStartup>(OnRepairStartup);
    }

    private void OnRepairStartup(Entity<ToggleableClothingComponent> ent, ref ComponentStartup args)
    {
        if (!_netMan.IsClient)
            _wgStarted.Add(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_wgStarted.Count == 0)
            return;

        // Checked a tick later, once a new suit's map init has spawned its parts.
        foreach (var uid in _wgStarted.ToArray())
        {
            RepairParts(uid);
        }

        _wgStarted.Clear();
    }

    /// <summary>
    /// Spawns the parts a map-initialised suit is missing, such as a hood whose prototype a migration deleted when its
    /// ship was loaded. Upstream spawns them only on map init, which a loaded suit doesn't run again, so it was left with
    /// nothing to toggle and no action.
    /// </summary>
    private void RepairParts(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid)
            || MetaData(uid).EntityLifeStage < EntityLifeStage.MapInitialized
            || !TryComp<ToggleableClothingComponent>(uid, out var comp)
            || comp.Container == null)
            return;

        var prototypes = new Dictionary<string, Robust.Shared.Prototypes.EntProtoId>(comp.ClothingPrototypes);
        if (comp.ClothingPrototype is { } single && !string.IsNullOrEmpty(comp.Slot))
            prototypes.TryAdd(comp.Slot, single);

        if (prototypes.Count == 0)
            return;

        var repaired = false;
        foreach (var (part, _) in new Dictionary<EntityUid, string>(comp.ClothingUids))
        {
            if (Exists(part))
                continue;

            comp.ClothingUids.Remove(part);
            repaired = true;
        }

        var xform = Transform(uid);
        foreach (var (slot, proto) in prototypes)
        {
            if (comp.ClothingUids.ContainsValue(slot))
                continue;

            var spawned = SpawnAttachedTo(proto, xform.Coordinates);
            var attached = EnsureComp<AttachedClothingComponent>(spawned);
            attached.AttachedUid = uid;
            EnsureComp<ContainerManagerComponent>(spawned);

            comp.ClothingUids.Add(spawned, slot);
            _containerSystem.Insert(spawned, comp.Container, containerXform: xform);
            Dirty(spawned, attached);
            repaired = true;
        }

        if (comp.ActionEntity is not { } existing || !Exists(existing))
        {
            comp.ActionEntity = null;
            if (_actionContainer.EnsureAction(uid, ref comp.ActionEntity, out var action, comp.Action))
                _actionsSystem.SetEntityIcon(comp.ActionEntity.Value, uid, action);
            repaired = true;
        }

        if (!repaired)
            return;

        Dirty(uid, comp);
        Log.Info($"Restored the attached parts of {ToPrettyString(uid)}, which it was loaded without.");

        // A suit already worn gets its toggle action back.
        if (comp.ActionEntity is { } actionId
            && _inventorySystem.InSlotWithFlags(uid, comp.RequiredFlags)
            && _containerSystem.TryGetContainingContainer((uid, xform), out var container))
        {
            _actionsSystem.AddAction(container.Owner, actionId, uid);
        }
    }
}
