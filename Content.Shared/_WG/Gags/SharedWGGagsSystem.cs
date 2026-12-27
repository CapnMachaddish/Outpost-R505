using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Gags;

/// <summary>Sets the colours of recolourable items, including the ones a loadout spawns.</summary>
public abstract partial class SharedWGGagsSystem : EntitySystem
{
    /// <summary>How far from the wearer a loadout item that nothing could hold may lie, in tiles.</summary>
    private const float DropRange = 1.5f;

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
        PassToParts((ent, ent.Comp), defaults);
    }

    /// <summary>
    /// Recolours the pieces a suit attaches, as its <see cref="WGGagsPartsComponent"/> maps them: a piece's colour
    /// follows its suit colour once that differs from the suit's default, else keeps the piece's own default.
    /// </summary>
    private void PassToParts(Entity<WGGagsComponent> suit, List<Color>? suitDefaults)
    {
        if (!TryComp<WGGagsPartsComponent>(suit, out var parts) ||
            !TryComp<ToggleableClothingComponent>(suit, out var toggleable))
            return;

        foreach (var (part, slot) in toggleable.ClothingUids)
        {
            if (!parts.Parts.TryGetValue(slot, out var map) ||
                !TryComp<WGGagsComponent>(part, out var partGags) ||
                DefaultColors(MetaData(part).EntityPrototype) is not { } partDefaults)
                continue;

            var colors = new List<Color>(partDefaults.Count);
            for (var i = 0; i < partDefaults.Count; i++)
            {
                var from = i < map.Count ? map[i] - 1 : -1;
                var changed = from >= 0 && from < suit.Comp.Colors.Count &&
                              (suitDefaults == null || from >= suitDefaults.Count ||
                               suit.Comp.Colors[from].ToHexNoAlpha() != suitDefaults[from].ToHexNoAlpha());
                colors.Add(changed ? suit.Comp.Colors[from] : partDefaults[i]);
            }

            SetColors((part, partGags), colors);
        }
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

        // Packed into storage: the newest of its kind, which is the one just spawned. It may lie at the wearer's feet,
        // when neither a storage nor a hand could take it.
        var feet = _transform.GetMapCoordinates(wearer);
        EntityUid? packed = null;
        var query = EntityQueryEnumerator<WGGagsComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == item.Id
                && (packed == null || uid.Id > packed.Value.Id)
                && (_transform.ContainsEntity(wearer, uid) || _transform.GetMapCoordinates(uid).InRange(feet, DropRange)))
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
