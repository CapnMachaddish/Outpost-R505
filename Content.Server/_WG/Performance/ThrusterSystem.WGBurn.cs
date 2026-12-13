using Content.Server.Shuttles.Components;

namespace Content.Server.Shuttles.Systems;

/// <summary>Thruster flames visit only the thrusters with something in them, instead of every thruster each tick.</summary>
public sealed partial class ThrusterSystem
{
    /// <summary>Thrusters with something in their flame.</summary>
    private readonly HashSet<EntityUid> _wgBurning = new();

    private readonly List<EntityUid> _wgBurnNow = new();

    /// <summary>Whether a thruster is visited for something in its flame.</summary>
    public bool WGIsBurning(EntityUid uid) => _wgBurning.Contains(uid);

    /// <summary>
    /// Starts visiting a thruster. The walk moved every thruster's next burn on as it passed, so one left alone catches
    /// up here rather than burning once a tick until it has.
    /// </summary>
    internal void WGStartBurning(Entity<ThrusterComponent> ent)
    {
        if (!_wgBurning.Add(ent))
            return;

        var now = _timing.CurTime;
        var cooldown = ent.Comp.FireCooldown;
        if (ent.Comp.NextFire <= now && cooldown > TimeSpan.Zero)
            ent.Comp.NextFire += cooldown * (Math.Floor((now - ent.Comp.NextFire) / cooldown) + 1);
    }

    /// <summary>Burns what is in each thruster's flame, as often as it fires.</summary>
    private void WGBurn()
    {
        if (_wgBurning.Count == 0)
            return;

        _wgBurnNow.Clear();
        _wgBurnNow.AddRange(_wgBurning);
        var now = _timing.CurTime;
        foreach (var thruster in _wgBurnNow)
        {
            if (!TryComp<ThrusterComponent>(thruster, out var comp) || comp.Colliding.Count == 0)
            {
                _wgBurning.Remove(thruster);
                continue;
            }

            if (comp.NextFire > now || Paused(thruster))
                continue;

            comp.NextFire += comp.FireCooldown;
            if (!comp.Firing || comp.Damage == null)
                continue;

            foreach (var uid in comp.Colliding.ToArray())
            {
                _damageable.TryChangeDamage(uid, comp.Damage);
            }
        }
    }
}
