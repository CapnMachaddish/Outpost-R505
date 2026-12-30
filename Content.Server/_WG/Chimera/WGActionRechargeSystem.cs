using Content.Shared._WG.Chimera;
using Content.Shared.Actions;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Chimera;

/// <summary>Copies an action gun's recharge to its action: the gun itself is never sent to the player.</summary>
public sealed partial class WGActionRechargeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<WGActionRechargeComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var (start, end) = Recharge(uid);
            if (comp.Start == start && comp.End == end)
                continue;

            comp.Start = start;
            comp.End = end;
            Dirty(uid, comp);
        }
    }

    /// <summary>The span of the shot now recharging, or an empty one while the gun is full.</summary>
    private (TimeSpan Start, TimeSpan? End) Recharge(EntityUid action)
    {
        if (!_actions.TryGetActionData(action, out var data) ||
            !TryComp<ActionGunComponent>(data.AttachedEntity, out var actionGun) ||
            actionGun.ActionEntity != action ||
            !TryComp<RechargeBasicEntityAmmoComponent>(actionGun.Gun, out var recharge) ||
            !TryComp<BasicEntityAmmoProviderComponent>(actionGun.Gun, out var ammo) ||
            ammo.Count is not { } count || count >= ammo.Capacity ||
            recharge.NextCharge is not { } next || next <= _timing.CurTime)
        {
            return (TimeSpan.Zero, null);
        }

        return (next - TimeSpan.FromSeconds(recharge.RechargeCooldown), next);
    }
}
