using Content.Server._WG.Fire;
using Content.Shared._ES.TileFires;
using Content.Shared.Atmos.Components;
using Content.Shared.Mobs.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class FlammableSystem
{
    [Dependency] private WGGroundFireSystem _wgGroundFire = default!;
    [Dependency] private SharedPhysicsSystem _wgPhysics = default!;

    private readonly HashSet<EntityUid> _wgFireContacts = new();

    /// <summary>Full rain removes two stacks per second. Even light rain beats a tile's growth.</summary>
    private void WgApplyRain(EntityUid uid, FlammableComponent fire)
    {
        if (!fire.OnFire || !fire.CanExtinguish)
            return;

        var rain = _wgGroundFire.RainOn(uid);
        if (rain > 0f)
            AdjustFireStacks(uid, -2f * rain, fire);
    }

    /// <summary>Keep transferring heat to mobs still touching a tile, once per mob regardless of fixture count.</summary>
    private void WgBurnContacts(EntityUid uid, FlammableComponent fire)
    {
        if (!fire.BasicFireSpread || !HasComp<ESTileFireComponent>(uid))
            return;

        _wgFireContacts.Clear();
        _wgPhysics.GetContactingEntities(uid, _wgFireContacts);
        foreach (var other in _wgFireContacts)
        {
            if (!HasComp<MobStateComponent>(other) || !_wgFlammableQuery.TryComp(other, out var mob) ||
                !mob.FireSpread || mob.Resisting)
                continue;

            AdjustFireStacks(other, fire.FireStacks * fire.BasicFireSpreadStackPercentage, mob);
            if (!mob.OnFire && mob.FireStacks > 0)
                Ignite(other, uid, mob);
        }
    }

    /// <summary>How many of these stacks a mob really gains. A loss is always the same.</summary>
    private float WgStacksGained(EntityUid uid, float stacks)
    {
        if (stacks <= 0f || !HasComp<MobStateComponent>(uid))
            return stacks;

        var ev = new WGFireStacksGainedEvent(stacks);
        RaiseLocalEvent(uid, ref ev);
        return ev.Stacks;
    }

    /// <summary>Give small burns more weight on mobs, meeting the normal damage curve at ten stacks.</summary>
    private float WgDamageStacks(EntityUid uid, float stacks)
    {
        if (!HasComp<MobStateComponent>(uid))
            return stacks;

        var ev = new WGFireDamageEvent(stacks < 10f ? MathF.Sqrt(10f * stacks) : stacks);
        RaiseLocalEvent(uid, ref ev);
        return ev.Weight;
    }
}
