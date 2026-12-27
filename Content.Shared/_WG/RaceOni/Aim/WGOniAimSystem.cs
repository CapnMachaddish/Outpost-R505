using Content.Shared._DV.Weapons.Ranged.Components;
using Content.Shared._WG.RaceOni.SharedGourd;
using Content.Shared._WG.RaceOni.Tripod;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Shared._WG.RaceOni.Aim;

/// <summary>
/// Works out the one spread factor in force for a body and puts it on its <see cref="PlayerAccuracyModifierComponent"/>.
/// The factor itself changes, so whatever applies it to a gun needs to know nothing of this.
/// </summary>
public sealed partial class WGOniAimSystem : EntitySystem
{
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    /// <summary>Call this whenever something that counts begins or ends. Safe to call for any body.</summary>
    public void Refresh(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (TryComp<PlayerAccuracyModifierComponent>(uid, out var accuracy))
        {
            var aim = EnsureComp<WGOniAimComponent>(uid);
            aim.Usual ??= accuracy.SpreadMultiplier;
            var factor = aim.Usual.Value;
            if (TryComp<WGPlantedComponent>(uid, out var planted) && planted.LifeStage <= ComponentLifeStage.Running)
                factor = MathF.Min(factor, planted.Spread);

            if (TryComp<WGSakeStateComponent>(uid, out var sake) && sake.LifeStage <= ComponentLifeStage.Running && sake.Drunk)
                factor *= sake.Spread;

            accuracy.SpreadMultiplier = factor;
        }

        foreach (var held in _hands.EnumerateHeld(uid))
        {
            if (HasComp<GunComponent>(held))
                _gun.RefreshModifiers(held);
        }
    }
}
