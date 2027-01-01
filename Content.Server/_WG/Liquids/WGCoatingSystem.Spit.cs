using System.Numerics;
using Content.Server._WG.Xenonids.Acid;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Acid;
using Content.Shared._WG.Xenonids.Projectile;
using Content.Shared._WG.Xenonids.Projectile.Spit;
using Content.Shared._WG.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Projectiles;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Liquids;

/// <summary>Cosmetic impact only. The xenonid ability owns all corrosion and removal.</summary>
[RegisterComponent]
public sealed partial class WGSpitSplashComponent : Component;

public sealed partial class WGCoatingSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly Color Spit = Color.FromHex("#ADFA43");

    private void InitializeSpit()
    {
        SubscribeLocalEvent<WGSpitSplashComponent, ProjectileHitEvent>(OnSpit,
            after: [typeof(XenoProjectileSystem), typeof(XenoAcidSystem), typeof(XenoSpitSystem)]);
        SubscribeLocalEvent<WGMachineAcidComponent, WGAcidRehitEvent>(OnRehit);
        TrackAcid<WGMachineAcidComponent>();
        TrackAcid<UserAcidedComponent>();
        TrackAcid<TimedCorrodingComponent>();
        TrackAcid<DamageableCorrodingComponent>();
    }

    private bool XenoAcid(EntityUid uid) => HasComp<UserAcidedComponent>(uid) ||
        HasComp<WGMachineAcidComponent>(uid) || HasComp<TimedCorrodingComponent>(uid) ||
        HasComp<DamageableCorrodingComponent>(uid);

    /// <summary>Lifetime follows the ability, including extensions, wipes and early removal.</summary>
    private void TrackAcid<T>() where T : Component
    {
        SubscribeLocalEvent<T, ComponentStartup>((Entity<T> ent, ref ComponentStartup ev) =>
        {
            if (!CanCoat(ent))
                return;

            var stain = new WGStain(Spit, WGFinish.Acid, 0.85f, _random.NextFloat(1, 100), TimeSpan.MaxValue);
            if (ent.Comp is WGMachineAcidComponent acid)
            {
                // Both direct hits and secondary splashes use the source in hull coordinates.
                stain = stain with { Coverage = 0.25f, Impacts = new WGSpitPattern() };
                if (TryComp<WGCoatingComponent>(ent.Owner, out var coat) && coat.Own.Impacts != null)
                {
                    if (coat.Own.WetUntil > _time.CurTime)
                        stain = stain with { Impacts = coat.Own.Impacts, Seed = coat.Own.Seed, Coverage = coat.Own.Coverage };
                    coat.Own = default;
                }

                if (acid.Source is { } source)
                {
                    var marks = HitPatch(stain.Impacts!, ImpactPoint(ent.Owner, source) * 0.86f);
                    stain = stain with { Impacts = marks, Coverage = Strength(marks) };
                }
            }
            Show(ent, stain);
        });
        SubscribeLocalEvent<T, ComponentShutdown>((Entity<T> ent, ref ComponentShutdown ev) =>
        {
            if (!TerminatingOrDeleted(ent.Owner))
                Show(ent, SurfaceMark(Surface(ent)));
        });
    }

    private Vector2 ImpactPoint(EntityUid uid, EntityUid source)
    {
        var local = Vector2.Transform(_transform.GetWorldPosition(source), _transform.GetInvWorldMatrix(uid));
        var bounds = _lookup.GetAABBNoContainer(uid, Vector2.Zero, Angle.Zero);
        return Vector2.Clamp(local, bounds.BottomLeft, bounds.TopRight);
    }

    private static float Strength(WGSpitPattern marks) => Math.Max(marks.A.Z, Math.Max(marks.B.Z, marks.C.Z));

    /// <summary>Only the cosmetic pattern stacks. The xenonid ability owns the damage and wipe timer.</summary>
    private void MarkImpact(EntityUid uid, Vector2 point)
    {
        var active = HasComp<WGMachineAcidComponent>(uid);
        var old = CompOrNull<WGCoatingComponent>(uid)?.Visible ?? default;
        if (!active && old.Coverage > 0f && !Fades(old.Finish))
            return;

        var existing = old.WetUntil > _time.CurTime ? old.Impacts : null;
        var marks = HitPatch(existing ?? new WGSpitPattern(), point);
        var amount = Strength(marks);
        var seed = existing == null ? _random.NextFloat(1, 100) : old.Seed;
        var mark = new WGStain(Spit, active ? WGFinish.Acid : WGFinish.Spatter, amount, seed,
            active ? TimeSpan.MaxValue : _time.CurTime + TimeSpan.FromSeconds(9), Impacts: marks);
        if (!active)
            EnsureComp<WGCoatingComponent>(uid).Own = mark;
        Show(uid, mark);
    }

    /// <summary>Build up the nearest patch within half a tile. Replace the weakest when all slots are full.</summary>
    private static WGSpitPattern HitPatch(WGSpitPattern marks, Vector2 point)
    {
        float Distance(Vector3 p) => p.Z > 0f ? Vector2.DistanceSquared(point, new Vector2(p.X, p.Y)) : float.MaxValue;
        var (a, b, c) = marks;
        var da = Distance(a);
        var db = Distance(b);
        var dc = Distance(c);
        var nearest = Math.Min(da, Math.Min(db, dc));
        if (nearest <= 0.25f)
        {
            static Vector3 Deepen(Vector3 p) => new(p.X, p.Y, Math.Min(1f, p.Z + 0.25f));
            if (nearest == da)
                return marks with { A = Deepen(a) };
            return nearest == db ? marks with { B = Deepen(b) } : marks with { C = Deepen(c) };
        }

        var fresh = new Vector3(point, 0.25f);
        if (a.Z <= b.Z && a.Z <= c.Z)
            return marks with { A = fresh };
        return b.Z <= c.Z ? marks with { B = fresh } : marks with { C = fresh };
    }

    private void OnRehit(Entity<WGMachineAcidComponent> target, ref WGAcidRehitEvent hit)
    {
        if (CanCoat(target))
            MarkImpact(target, ImpactPoint(target, hit.Source) * 0.86f);
    }

    private void OnSpit(Entity<WGSpitSplashComponent> shot, ref ProjectileHitEvent hit)
    {
        var uid = hit.Target;
        if (hit.Handled || TerminatingOrDeleted(uid) || HasComp<XenoComponent>(uid) || !CanCoat(uid))
            return;

        var xf = Transform(uid);
        if (xf.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return;
        var origin = _map.WorldToLocal(grid, map, _transform.GetWorldPosition(xf));
        var incoming = CompOrNull<PhysicsComponent>(shot.Owner)?.LinearVelocity ?? Vector2.Zero;
        var side = incoming.LengthSquared() > 0.001f
            ? (-_transform.GetWorldRotation(grid)).RotateVec(-incoming.Normalized())
            : Vector2.UnitY;
        if (HasComp<WGMachineAcidComponent>(uid) || Chassis(uid))
        {
            var local = ImpactPoint(uid, shot.Owner);
            origin = _map.WorldToLocal(grid, map, Vector2.Transform(local, _transform.GetWorldMatrix(uid)));
            // Pull the stain slightly inside the collision edge so it lands on opaque armour.
            if (!HasComp<WGMachineAcidComponent>(uid))
                MarkImpact(uid, local * 0.86f);
        }
        else if (xf.Anchored)
        {
            origin += side * 0.48f;
            if (!XenoAcid(uid) && !HasComp<WGAcidFilmComponent>(uid))
            {
                Stain(uid, Spit, WGFinish.Spatter, 0.65f);
                Face(uid, side);
            }
        }
        else if (!XenoAcid(uid))
            Stain(uid, Spit, WGFinish.Spatter, 0.36f);

        RaiseNetworkEvent(new WGSplashEvent
        {
            Grid = GetNetEntity(grid),
            Origin = origin,
            Ends = new[] { origin + side * 0.55f },
            Tint = Spit,
            Mist = true,
        }, Filter.Pvs(uid));
    }
}
