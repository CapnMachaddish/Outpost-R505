using Content.Shared.Inventory;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Gags;

/// <summary>Sets the colours of recolourable items, including the ones a loadout spawns.</summary>
public abstract partial class SharedWGGagsSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Recolours an item. Missing colours keep the prototype's; extra ones are ignored.</summary>
    public void SetColors(Entity<WGGagsComponent?> ent, List<Color> colors)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        var defaults = DefaultColors(MetaData(ent).EntityPrototype);
        var count = defaults?.Count ?? ent.Comp.Colors.Count;
        var result = new List<Color>(count);
        for (var i = 0; i < count; i++)
        {
            result.Add(i < colors.Count ? colors[i].WithAlpha(1f) : defaults?[i] ?? ent.Comp.Colors[i]);
        }

        ent.Comp.Colors = result;
        Dirty(ent);
        OnColorsChanged((ent, ent.Comp));
    }

    /// <summary>The colours an item prototype starts with, or null when it isn't recolourable.</summary>
    public List<Color>? DefaultColors(EntityPrototype? proto)
    {
        if (proto == null || !proto.TryComp<WGGagsComponent>(out var gags, Factory))
            return null;

        return gags.Colors;
    }

    /// <summary>The colours an item prototype starts with, or null when it isn't recolourable.</summary>
    public List<Color>? DefaultColors(EntProtoId id)
    {
        return _prototype.TryIndex(id, out var proto) ? DefaultColors(proto) : null;
    }

    /// <summary>
    /// The recolourable item a loadout puts on, if it has one: the first in slot order, else the first it packs into
    /// storage, such as a weapon in the backpack.
    /// </summary>
    public EntProtoId? ColorableItem(LoadoutPrototype loadout)
    {
        foreach (var (_, proto) in loadout.Equipment)
        {
            if (DefaultColors(proto) != null)
                return proto;
        }

        foreach (var (_, protos) in loadout.Storage)
        {
            foreach (var proto in protos)
            {
                if (DefaultColors(proto) != null)
                    return proto;
            }
        }

        return null;
    }

    /// <summary>Gives the item a loadout just put on the colours the player picked for it.</summary>
    public void ApplyLoadout(EntityUid wearer, LoadoutPrototype proto, Loadout loadout)
    {
        if (loadout.WGGagsColors is not { Count: > 0 } colors || ColorableItem(proto) is not { } item)
            return;

        foreach (var (slot, id) in proto.Equipment)
        {
            if (id != item ||
                !_inventory.TryGetSlotEntity(wearer, slot, out var worn) ||
                MetaData(worn.Value).EntityPrototype is not { } wornProto ||
                wornProto.ID != id)
                continue;

            SetColors(worn.Value, colors);
            return;
        }

        // Packed into storage: the newest of its kind the wearer carries, which is the one just spawned.
        EntityUid? packed = null;
        var query = EntityQueryEnumerator<WGGagsComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == item.Id
                && (packed == null || uid.Id > packed.Value.Id)
                && _transform.ContainsEntity(wearer, uid))
            {
                packed = uid;
            }
        }

        if (packed != null)
            SetColors(packed.Value, colors);
    }

    protected virtual void OnColorsChanged(Entity<WGGagsComponent> ent)
    {
    }
}
