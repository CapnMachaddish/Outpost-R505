using Content.Shared._NF.Interaction.Components;
using Robust.Shared.Network;

namespace Content.Shared._NF.Interaction.Systems;

public sealed partial class HandPlaceholderSystem
{
    [Dependency] private INetManager _wgNet = default!;

    private void WgInitializeLinks()
    {
        SubscribeLocalEvent<HandPlaceholderRemoveableComponent, ComponentStartup>(OnWgItemStartup);
        SubscribeLocalEvent<HandPlaceholderComponent, ComponentShutdown>(OnWgPlaceholderShutdown);
    }

    /// <summary>An item loaded from a save has its placeholder already.</summary>
    private void OnWgItemStartup(Entity<HandPlaceholderRemoveableComponent> ent, ref ComponentStartup args)
    {
        WgLink(ent);
    }

    private void WgLink(Entity<HandPlaceholderRemoveableComponent> item)
    {
        if (_wgNet.IsServer && TryComp<HandPlaceholderComponent>(item.Comp.Placeholder, out var placeholder))
            placeholder.WgItem = item;
    }

    /// <summary>
    /// An item taken out of a stowed module outlives the module and its placeholder, as an ID card does when its cyborg's ship
    /// is sold. It forgets the placeholder before its state is next sent, which would log an error for each viewer.
    /// </summary>
    private void OnWgPlaceholderShutdown(Entity<HandPlaceholderComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.WgItem is not { } item || TerminatingOrDeleted(item)
            || !TryComp<HandPlaceholderRemoveableComponent>(item, out var removeable) || removeable.Placeholder != ent.Owner)
            return;

        removeable.Placeholder = EntityUid.Invalid;
        Dirty(item, removeable);
    }
}
