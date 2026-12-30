using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._Mono.Blocking.Components;
using Content.Shared._WG.EnergyShield;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Augments;

/// <summary>
/// Decides whether a raised hand shield covers a hit, on both sides, so a shooter's client stops its predicted shot at
/// the shield instead of showing a hit the server will refuse.
/// </summary>
public abstract partial class SharedWGHandShieldSystem : EntitySystem
{
    [Dependency] private WGEnergyShieldSystem _energyShield = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private TimeSpan _nextShootPopup;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHandShieldUserComponent, ProjectileReflectAttemptEvent>(OnProjectile);
        SubscribeLocalEvent<WGHandShieldUserComponent, ShotAttemptedEvent>(OnShotAttempted);
    }

    /// <summary>Refuses a carried gun while the shield is up, as a held shield does, unless it is cleared for one.</summary>
    private void OnShotAttempted(Entity<WGHandShieldUserComponent> ent, ref ShotAttemptedEvent args)
    {
        if (args.Cancelled
            || TryComp<CanShootWithShieldComponent>(args.Used, out var exempt) && exempt.Enabled
            || Transform(args.Used).ParentUid != ent.Owner
            || !TryComp<WGHandShieldComponent>(ent.Comp.Part, out var shield)
            || shield.Collapsed)
            return;

        args.Cancel();
        // The attempt repeats every tick while the trigger is held.
        if (!_timing.IsFirstTimePredicted || _timing.CurTime < _nextShootPopup)
            return;

        _nextShootPopup = _timing.CurTime + TimeSpan.FromSeconds(1);
        _popup.PopupClient(Loc.GetString("shield-user-attempt-shoot"), ent, ent);
    }

    private void OnProjectile(Entity<WGHandShieldUserComponent> ent, ref ProjectileReflectAttemptEvent args)
    {
        if (args.Cancelled || FieldMeetsShot(ent, args.Component.Shooter, args.ProjUid))
            return;

        var travel = _physics.GetMapLinearVelocity(args.ProjUid) - _physics.GetMapLinearVelocity(ent);
        if (!Covers(ent, -travel, out var shield))
            return;

        args.Cancelled = true;
        ProjectileBlocked(ent, shield, args.ProjUid, args.Component.Damage.GetTotal().Float());
    }

    /// <summary>
    /// Whether a running energy field meets this shot first. The field sits outside the hand shield, so the shield only
    /// gets the shots it lets through.
    /// </summary>
    protected bool FieldMeetsShot(EntityUid body, EntityUid? shooter, EntityUid? shot)
    {
        return shot is { } tool && _energyShield.MeetsShot(body, shooter, tool);
    }

    /// <summary>Whether the body's raised shield covers a hit coming at it from the given direction.</summary>
    protected bool Covers(Entity<WGHandShieldUserComponent> ent, Vector2 from,
        [NotNullWhen(true)] out WGHandShieldComponent? shield)
    {
        if (!TryComp(ent.Comp.Part, out shield) || shield.Collapsed || from.LengthSquared() < 1e-6f)
            return false;

        var facing = _transform.GetWorldRotation(ent).ToWorldVec();
        return Vector2.Dot(facing, Vector2.Normalize(from)) >= Math.Cos(shield.Arc.Theta / 2);
    }

    /// <summary>A shot the shield covered, already refused.</summary>
    protected abstract void ProjectileBlocked(Entity<WGHandShieldUserComponent> ent, WGHandShieldComponent shield,
        EntityUid projectile, float damage);
}
