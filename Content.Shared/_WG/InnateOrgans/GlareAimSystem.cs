using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>Widens the spread of guns held by someone the light blinds. Shared, so the client predicts the same shots.</summary>
public sealed partial class GlareAimSystem : EntitySystem
{
    [Dependency] private SharedGunSystem _guns = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLightBlindEyesComponent, GunRefreshModifiersEvent>(OnRefresh);
    }

    private void OnRefresh(Entity<WGLightBlindEyesComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (ent.Comp.Glare <= 0f || ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        var spread = 1f + ent.Comp.MaxSpread * ent.Comp.Glare;
        // Never narrower than the gun already was.
        var limit = MathHelper.DegreesToRadians(ent.Comp.MaxAngle);
        args.MinAngle = Math.Max(args.MinAngle, Math.Min(args.MinAngle * spread, limit));
        args.MaxAngle = Math.Max(args.MaxAngle, Math.Min(args.MaxAngle * spread, limit));
        args.AngleIncrease *= spread;
    }

    /// <summary>Works the spread of the gun in hand out again.</summary>
    public void RefreshGun(EntityUid body)
    {
        if (_hands.TryGetActiveItem(body, out var held) && TryComp<GunComponent>(held, out var gun))
            _guns.RefreshModifiers((held.Value, gun), body);
    }
}
