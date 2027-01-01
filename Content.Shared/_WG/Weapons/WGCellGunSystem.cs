using Content.Shared.Containers.ItemSlots;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Weapons;

/// <summary>Uses the loaded cell's sound and firing delay.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGCellGunComponent : Component
{
}

/// <summary>Firing settings for a power cell.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGCellShotComponent : Component
{
    /// <summary>Sound played on each shot.</summary>
    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    /// <summary>Multiplier for the time between shots.</summary>
    [DataField]
    public float DelayMultiplier = 1f;
}

/// <summary>Applies the loaded cell's firing settings.</summary>
public sealed partial class WGCellGunSystem : EntitySystem
{
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private SharedGunSystem _guns = default!;

    private const string Magazine = "gun_magazine";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGCellGunComponent, EntInsertedIntoContainerMessage>(OnCellChanged);
        SubscribeLocalEvent<WGCellGunComponent, EntRemovedFromContainerMessage>(OnCellChanged);
        SubscribeLocalEvent<WGCellGunComponent, GunRefreshModifiersEvent>(OnRefresh);
    }

    private void OnCellChanged(EntityUid uid, WGCellGunComponent component, ContainerModifiedMessage args)
    {
        if (args.Container.ID == Magazine)
            _guns.RefreshModifiers(uid);
    }

    private WGCellShotComponent? GetCell(EntityUid gun)
    {
        return _slots.TryGetSlot(gun, Magazine, out var slot)
            ? CompOrNull<WGCellShotComponent>(slot.Item)
            : null;
    }

    private void OnRefresh(Entity<WGCellGunComponent> gun, ref GunRefreshModifiersEvent args)
    {
        if (GetCell(gun.Owner) is not { } cell)
            return;

        args.SoundGunshot = cell.Sound;
        args.FireRate /= cell.DelayMultiplier;
    }
}
