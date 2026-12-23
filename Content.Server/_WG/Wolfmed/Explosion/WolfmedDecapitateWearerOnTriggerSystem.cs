using System.Linq;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Wolfmed.Explosion;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Inventory;
using Robust.Shared.Containers;

namespace Content.Server._WG.Wolfmed.Explosion;

/// <summary>Takes the wearer's head off when a worn <see cref="WolfmedDecapitateWearerOnTriggerComponent"/> triggers.</summary>
public sealed partial class WolfmedDecapitateWearerOnTriggerSystem : EntitySystem
{
    [Dependency] private AmputationSystem _amputation = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private InventorySystem _inventory = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WolfmedDecapitateWearerOnTriggerComponent, TriggerEvent>(OnTrigger);
    }

    private void OnTrigger(EntityUid uid, WolfmedDecapitateWearerOnTriggerComponent component, TriggerEvent args)
    {
        if (TryGetWearer((uid, component)) is { } wearer)
            TryDecapitate(wearer);
    }

    private EntityUid? TryGetWearer(Entity<WolfmedDecapitateWearerOnTriggerComponent> ent)
    {
        if (!_inventory.TryGetContainingSlot(ent.Owner, out var slot) || (slot.SlotFlags & ent.Comp.Slots) == 0)
            return null;

        return _container.TryGetContainingContainer(ent.Owner, out var container) ? container.Owner : null;
    }

    /// <summary>Severs every head the body has. Returns how many came off.</summary>
    public int TryDecapitate(EntityUid body)
    {
        var severed = 0;
        foreach (var (head, _) in _body.GetBodyChildrenOfType(body, BodyPartType.Head).ToList())
        {
            // Skips WolfmedSeverAttemptEvent on purpose, since a collar sits under any helmet.
            if (_amputation.TryAmputate(body, head))
                severed++;
        }

        return severed;
    }
}
