using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Damage;
using Robust.Client.Graphics;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;

namespace Content.Client.Overlays;

public sealed partial class ShowHealthIconsSystem
{
    /// <summary>
    /// ARREST: a body whose heart has stopped is MobState.Critical and looks dead to everyone examining it.
    /// A medical HUD is what tells the two apart, so an arrested patient wears a flatline instead of the
    /// ordinary critical icon.
    /// </summary>
    private static readonly ProtoId<HealthIconPrototype> ArrestIcon = "WGHealthIconWolfmedArrest";
    [Dependency] private IOverlayManager _wolfmedOverlays = default!;

    /// <summary>Suppress the stock badge only when this equipment already draws a Wolfmed reading.</summary>
    private bool WolfmedMeterVisible(Entity<DamageableComponent> entity) =>
        entity.Comp.DamageContainerID is { } container &&
        _wolfmedOverlays.TryGetOverlay<EntityHealthBarOverlay>(out var bars) &&
        bars.DamageContainers.Contains(container) && bars.HasWolfmedReading(entity.Owner, out var reading) &&
        reading.Reserve < 100;

    /// <summary>M1a: whether the local player sees health icons, for the Call for help flag.</summary>
    public bool WolfmedHudActive => IsActive;

    private HealthIconPrototype? WolfmedArrestIcon(EntityUid uid)
    {
        if (HasComp<WolfmedCardiacArrestComponent>(uid) && _prototypeMan.TryIndex(ArrestIcon, out var icon))
            return icon;

        return null;
    }
}
