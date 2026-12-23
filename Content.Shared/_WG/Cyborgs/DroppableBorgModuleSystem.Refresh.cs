using Content.Shared._NF.Interaction.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.Silicons.Borgs;

public sealed partial class DroppableBorgModuleSystem
{
    /// <summary>
    /// Brings a stowed module up to date with its prototype: something stowed for each hand, and each hand's current
    /// whitelist. A module saved on a ship can be older than either, and a stowed item can have been destroyed.
    /// </summary>
    public void WgRefresh(Entity<DroppableBorgModuleComponent> ent)
    {
        if (!_container.TryGetContainer(ent, ent.Comp.ContainerId, out var items))
        {
            WgFill(ent);
            return;
        }

        WgTopUp(ent, items);

        foreach (var item in items.ContainedEntities)
        {
            var placeholder = WgPlaceholder(item);
            var id = CompOrNull<HandPlaceholderComponent>(placeholder)?.Prototype;
            if (ent.Comp.Items.Find(slot => slot.Id == id) is { } hand)
                _placeholder.WgSetWhitelist(placeholder, hand.Whitelist);
        }
    }

    /// <summary>Stows an empty hand for each destroyed item, and a new item for each hand the module never had.</summary>
    private void WgTopUp(Entity<DroppableBorgModuleComponent> ent, BaseContainer items)
    {
        if (items.ContainedEntities.Count >= ent.Comp.Items.Count)
            return;

        // A destroyed item leaves its empty hand waiting in the module.
        var placeholders = _container.EnsureContainer<Container>(ent, ent.Comp.PlaceholderContainerId);
        var waiting = new HashSet<EntityUid>(placeholders.ContainedEntities);
        foreach (var item in items.ContainedEntities)
        {
            waiting.Remove(WgPlaceholder(item));
        }

        foreach (var placeholder in waiting)
        {
            _container.Insert(placeholder, items, force: true);
        }

        // Any hand still missing was never filled. A placeholder names the hand it belongs to.
        var filled = new List<EntProtoId?>();
        foreach (var item in items.ContainedEntities)
        {
            filled.Add(CompOrNull<HandPlaceholderComponent>(WgPlaceholder(item))?.Prototype);
        }

        foreach (var slot in ent.Comp.Items)
        {
            if (!filled.Remove(slot.Id) && TrySpawnInContainer(slot.Id, ent, ent.Comp.ContainerId, out var item))
                _placeholder.SpawnPlaceholder(placeholders, item.Value, slot.Id, slot.Whitelist);
        }
    }

    /// <summary>The placeholder of a stowed item's hand, or the item itself when it is one: an empty hand.</summary>
    private EntityUid WgPlaceholder(EntityUid item)
    {
        return CompOrNull<HandPlaceholderRemoveableComponent>(item)?.Placeholder ?? item;
    }
}
