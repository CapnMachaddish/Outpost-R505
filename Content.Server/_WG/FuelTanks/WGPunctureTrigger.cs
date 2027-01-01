using Content.Server.Destructible;
using Content.Server.Destructible.Thresholds.Triggers;
using Content.Shared.Damage;

namespace Content.Server._WG.FuelTanks;

/// <summary>
/// A destructible trigger that is reached when the last hit punctured the entity's <see cref="WGPunctureComponent"/>.
/// </summary>
[DataDefinition]
public sealed partial class WGPunctureTrigger : IThresholdTrigger
{
    public bool Reached(DamageableComponent damageable, DestructibleSystem system)
    {
#pragma warning disable CS0618 // A trigger is only given the component.
        var uid = damageable.Owner;
#pragma warning restore CS0618
        return system.EntityManager.TryGetComponent(uid, out WGPunctureComponent? puncture) && puncture.Punctured;
    }
}
