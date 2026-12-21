using Content.Shared._WG.ShipShields;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Network;

namespace Content.Shared._WG.BioAugments;

/// <summary>Marks the center of a short-lived amber shroud.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGBioSwarmComponent : Component;

/// <summary>Suppress firing and intercept incoming hits on creatures under a shroud.</summary>
public sealed partial class WGBioSwarmSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GunComponent, AttemptShootEvent>(OnShoot);
        SubscribeLocalEvent<MobStateComponent, ProjectileReflectAttemptEvent>(OnImpact);
        SubscribeLocalEvent<WGShipShieldHitscanTraceEvent>(OnTrace, after: [typeof(WGShipShieldHitscanSystem)]);
    }

    /// <summary>Check the actual position at shot or impact time, including entry and exit between ticks.</summary>
    public bool Covered(EntityUid target)
    {
        var query = EntityQueryEnumerator<WGBioSwarmComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (_interaction.InRangeUnobstructed(_transform.GetMapCoordinates(uid), target, 3f))
                return true;
        }

        return false;
    }

    private void OnShoot(Entity<GunComponent> ent, ref AttemptShootEvent args)
    {
        if (args.Cancelled)
            return;

        if (HasComp<WGChimeraMoltComponent>(args.User))
        {
            args.Cancelled = true;
            args.Message = Loc.GetString("wg-chimera-molt-gun");
            return;
        }

        if (!Covered(args.User))
            return;

        args.Cancelled = true;
        args.Message = Loc.GetString("wg-bio-shrouded");
    }

    private void OnImpact(Entity<MobStateComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        if (args.Cancelled || !Covered(ent))
            return;

        args.Cancelled = true;
        if (_net.IsServer)
            QueueDel(args.ProjUid);
    }

    private void OnTrace(ref WGShipShieldHitscanTraceEvent args)
    {
        if (!args.ProbeOnly && !args.Trace.Canceled)
            args.Trace.HitEntities.RemoveWhere(uid => HasComp<MobStateComponent>(uid) && Covered(uid));
    }
}
