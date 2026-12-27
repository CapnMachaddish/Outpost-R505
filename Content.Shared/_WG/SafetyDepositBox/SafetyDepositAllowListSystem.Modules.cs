using Content.Shared._NF.Interaction.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Silicons.Borgs;
using Content.Shared._WG.CyborgModules;
using Content.Shared.Access.Components;
using Content.Shared.Mind.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;

namespace Content.Shared._WG.SafetyDepositBox;

// A cyborg module is stored whole: taking something out of its hands would break it or have it issued again.
public sealed partial class SafetyDepositAllowListSystem
{
    /// <summary>
    /// Whether a cyborg module holds nothing but what it came with. Hands may be empty and tools gone. True for an item that
    /// is no module.
    /// </summary>
    public bool IsModuleAsIssued(EntityUid item)
    {
        if (!HasComp<BorgModuleComponent>(item))
            return true;

        // A bought start module has an owner already, who can't bank it as well.
        if (HasComp<WGCyborgModulePaidComponent>(item))
            return false;

        if (TryComp<ItemBorgModuleComponent>(item, out var tools)
            && _container.TryGetContainer(item, tools.ProvidedContainerId, out var provided))
        {
            var listed = new List<string>(tools.Items);
            foreach (var tool in provided.ContainedEntities)
            {
                if (MetaData(tool).EntityPrototype is not { } proto || !listed.Remove(proto.ID))
                    return false;
            }
        }

        if (!TryComp<DroppableBorgModuleComponent>(item, out var hands)
            || !_container.TryGetContainer(item, hands.ContainerId, out var stowed))
            return true;

        foreach (var held in stowed.ContainedEntities)
        {
            if (!HasComp<HandPlaceholderComponent>(held) && !IsHandAsIssued(hands, held))
                return false;
        }

        return true;
    }

    /// <summary>Whether what a hand holds is the unused item the hand came with.</summary>
    private bool IsHandAsIssued(DroppableBorgModuleComponent module, EntityUid held)
    {
        // The placeholder names the hand.
        if (!TryComp<HandPlaceholderRemoveableComponent>(held, out var removeable)
            || !TryComp<HandPlaceholderComponent>(removeable.Placeholder, out var placeholder)
            || MetaData(held).EntityPrototype?.ID is not { } proto
            || placeholder.Prototype?.Id != proto)
            return false;

        foreach (var hand in module.Items)
        {
            if (hand.Id.Id == proto)
                return !hand.WgEmpty && !IsSomeones(held);
        }

        return false;
    }

    /// <summary>A brain with a player in it, or an ID card with a name, access or a deed.</summary>
    private bool IsSomeones(EntityUid item)
    {
        if (TryComp<MindContainerComponent>(item, out var mind) && mind.HasMind)
            return true;

        return TryComp<IdCardComponent>(item, out var card)
            && (card.FullName != null
                || HasComp<ShuttleDeedComponent>(item)
                || TryComp<AccessComponent>(item, out var access) && access.Tags.Count > 0);
    }

    /// <summary>Whether the container holds a cyborg module's own tools, hands or empty hands.</summary>
    private bool IsModuleContainer(EntityUid owner, BaseContainer container)
    {
        if (!HasComp<BorgModuleComponent>(owner))
            return false;

        return TryComp<ItemBorgModuleComponent>(owner, out var tools) && container.ID == tools.ProvidedContainerId
            || TryComp<DroppableBorgModuleComponent>(owner, out var hands)
            && (container.ID == hands.ContainerId || container.ID == hands.PlaceholderContainerId);
    }

    /// <summary>The tools and gripped items in a cyborg module. Nothing for any other item.</summary>
    private List<EntityUid> ModuleContents(EntityUid item)
    {
        var contents = new List<EntityUid>();
        if (!HasComp<BorgModuleComponent>(item) || !TryComp<ContainerManagerComponent>(item, out var manager))
            return contents;

        foreach (var container in _container.GetAllContainers(item, manager))
        {
            if (IsModuleContainer(item, container))
                contents.AddRange(container.ContainedEntities);
        }

        return contents;
    }
}
