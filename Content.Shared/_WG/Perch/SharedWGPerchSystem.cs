using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._WG.Perch;

/// <summary>What someone sitting on a perch can't do, and what passes them and their perch by.</summary>
public abstract partial class SharedWGPerchSystem : EntitySystem
{
    [Dependency] protected ActionBlockerSystem Blocker = default!;
    [Dependency] protected SharedMapSystem Maps = default!;
    [Dependency] protected SharedPhysicsSystem Physics = default!;

    /// <summary>
    /// The fixture around a sitter that catches shots aimed at them. They are drawn higher than they stand, so such a shot
    /// may pass their body by. Any other shot goes through it.
    /// </summary>
    public const string AimFixture = "wg-perch-aim";

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPerchedComponent, ComponentStartup>(OnPerched);
        SubscribeLocalEvent<WGPerchedComponent, ComponentShutdown>(OnPerchedShutdown);
        SubscribeLocalEvent<WGPerchedComponent, UpdateCanMoveEvent>(OnCanMove);
        SubscribeLocalEvent<WGPerchedComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<WGPerchedComponent, ThrowAttemptEvent>(OnThrow);
        SubscribeLocalEvent<WGPerchedComponent, ShotAttemptedEvent>(OnShoot);
        SubscribeLocalEvent<WGPerchedComponent, BuckleAttemptEvent>(OnBuckle);
        SubscribeLocalEvent<WGPerchedComponent, PreventCollideEvent>(OnCollide);
        SubscribeLocalEvent<WGPerchedComponent, AttemptMobCollideEvent>(OnMobCollide);
        SubscribeLocalEvent<WGPerchedComponent, AttemptMobTargetCollideEvent>(OnMobTargetCollide);
        SubscribeLocalEvent<WGPerchTakenComponent, PreventCollideEvent>(OnSpotCollide);
    }

    private void OnPerched(Entity<WGPerchedComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnPerchedShutdown(Entity<WGPerchedComponent> ent, ref ComponentShutdown args)
    {
        Leaving(ent);
        if (!TerminatingOrDeleted(ent))
            Refresh(ent);
    }

    /// <summary>Called as someone stops sitting, for whatever reason.</summary>
    protected virtual void Leaving(Entity<WGPerchedComponent> ent)
    {
    }

    private void Refresh(EntityUid uid)
    {
        Blocker.UpdateCanMove(uid);
        if (HasComp<PhysicsComponent>(uid))
            Physics.RegenerateContacts(uid);
    }

    private void OnCanMove(Entity<WGPerchedComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage <= ComponentLifeStage.Running)
            args.Cancel();
    }

    private void OnAttack(Entity<WGPerchedComponent> ent, ref AttackAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnThrow(Entity<WGPerchedComponent> ent, ref ThrowAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnShoot(Entity<WGPerchedComponent> ent, ref ShotAttemptedEvent args)
    {
        if (CompOrNull<WGPercherComponent>(ent)?.Guns != WGPerchGuns.OneHanded || HasComp<WieldableComponent>(args.Used))
            args.Cancel();
    }

    /// <summary>They have to get down before they sit anywhere else.</summary>
    private void OnBuckle(Entity<WGPerchedComponent> ent, ref BuckleAttemptEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>
    /// The perch and what stands on its tile don't push a sitter off. Walls, windows and everything beside it are as solid
    /// as ever, and shots and thrown things still hit.
    /// </summary>
    private void OnCollide(Entity<WGPerchedComponent> ent, ref PreventCollideEvent args)
    {
        var shot = HasComp<ProjectileComponent>(args.OtherEntity);
        if (TryComp<FixturesComponent>(ent, out var fixtures) && fixtures.Fixtures.TryGetValue(AimFixture, out var aim)
            && ReferenceEquals(aim, args.OurFixture))
        {
            if (!shot || CompOrNull<TargetedProjectileComponent>(args.OtherEntity)?.Target != ent.Owner)
                args.Cancelled = true;
            return;
        }

        if (shot || !args.OurFixture.Hard || !args.OtherFixture.Hard)
            return;

        if (args.OtherEntity == ent.Comp.Spot || (args.OtherFixture.CollisionLayer & (int) CollisionGroup.Impassable) == 0
            && OnSameTile(ent, args.OtherEntity))
            args.Cancelled = true;
    }

    private bool OnSameTile(EntityUid sitter, EntityUid other)
    {
        var xform = Transform(sitter);
        var otherXform = Transform(other);
        return xform.GridUid is { } gridUid && otherXform.GridUid == gridUid && TryComp<MapGridComponent>(gridUid, out var grid)
               && Maps.TileIndicesFor(gridUid, grid, xform.Coordinates) == Maps.TileIndicesFor(gridUid, grid, otherXform.Coordinates);
    }

    private void OnMobCollide(Entity<WGPerchedComponent> ent, ref AttemptMobCollideEvent args)
    {
        args.Cancelled = true;
    }

    private void OnMobTargetCollide(Entity<WGPerchedComponent> ent, ref AttemptMobTargetCollideEvent args)
    {
        args.Cancelled = true;
    }

    /// <summary>Furniture doesn't catch what is thrown at whoever sits on it.</summary>
    private void OnSpotCollide(Entity<WGPerchTakenComponent> ent, ref PreventCollideEvent args)
    {
        if (HasComp<ThrownItemComponent>(args.OtherEntity) && HasComp<ItemComponent>(args.OtherEntity) && HasComp<WGPerchSpotComponent>(ent))
            args.Cancelled = true;
    }
}
