using Content.Shared.Silicons.Borgs.Components;

namespace Content.Server.Silicons.Borgs;

public sealed partial class BorgSystem
{
    /// <summary>
    /// The built-in items stowed in a module, made now if nothing has used the module yet. A cyborg that gets the module
    /// later finds the same ones.
    /// </summary>
    public List<EntityUid> WgStowedItems(Entity<ItemBorgModuleComponent> module)
    {
        if (!module.Comp.ItemsCreated)
        {
            module.Comp.ItemsCreated = true;
            foreach (var id in module.Comp.Items)
                TrySpawnInContainer(id, module, module.Comp.ProvidedContainerId, out _);
        }

        return new List<EntityUid>(module.Comp.ProvidedContainer.ContainedEntities);
    }
}