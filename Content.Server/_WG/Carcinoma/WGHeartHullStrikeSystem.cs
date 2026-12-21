using Content.Shared._WG.Vehicles.Base;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Interaction;
using Content.Shared.Mech.Components;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Carcinoma;

/// <summary>A floor eruption hits the hull covering it, even when the occupants are on an interior map.</summary>
[RegisterComponent]
public sealed partial class WGHeartHullStrikeComponent : Component
{
    /// <summary>Reach beyond the marked tile's centre.</summary>
    [DataField]
    public float Radius = 0.6f;

    /// <summary>Damage before hull modifiers and hardpoint routing.</summary>
    [DataField(required: true)]
    public DamageSpecifier Damage = new();
}

/// <summary>Resolve overlapping eruption tiles as one hit per chassis per tick.</summary>
public sealed partial class WGHeartHullStrikeSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly HashSet<EntityUid> _hit = new();
    private TimeSpan _lastStrike;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHeartHullStrikeComponent, MapInitEvent>(OnStrike);
    }

    private void OnStrike(Entity<WGHeartHullStrikeComponent> ent, ref MapInitEvent args)
    {
        if (_lastStrike != _timing.CurTime)
        {
            _lastStrike = _timing.CurTime;
            _hit.Clear();
        }

        var targets = new HashSet<Entity<DamageableComponent>>();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.Radius, targets, LookupFlags.Dynamic);
        foreach (var (uid, _) in targets)
        {
            if (!(HasComp<MechComponent>(uid) || HasComp<RMCVehicleComponent>(uid) || HasComp<VehicleComponent>(uid)) ||
                !_interaction.InRangeUnobstructed(ent.Owner, uid, 0f) || !_hit.Add(uid))
                continue;

            _damage.TryChangeDamage(uid, ent.Comp.Damage, origin: ent.Owner);
        }
    }
}
