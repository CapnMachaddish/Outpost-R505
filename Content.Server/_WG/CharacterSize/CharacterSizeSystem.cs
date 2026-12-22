using System.Numerics;
using Content.Server._WG.Activity;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared.Damage.Components;
using Content.Shared.Humanoid;
using Content.Shared.Sprite;
using Robust.Shared.Configuration;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Physics;

namespace Content.Server._WG.CharacterSize;

/// <summary>Fits the species fixture to the profile without making large mobs collide with door frames.</summary>
public sealed partial class CharacterSizeSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private WGActivitySystem _activity = default!;
    [Dependency] private BarotraumaSystem _barotrauma = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private BodyRigShapeSystem _shape = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();
        InitializeFurniture();
        InitializeDigestion();
        InitializeRides();
        InitializeLandings();
        InitializeToughness();
        SubscribeLocalEvent<HumanoidAppearanceComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<HumanoidAppearanceComponent, SizeCopiedEvent>(OnCopied);
    }

    /// <summary>Random humanoid spawners load a profile before body containers and fixtures exist.</summary>
    private void OnStartup(Entity<HumanoidAppearanceComponent> ent, ref ComponentStartup args)
    {
        if (HasComp<StaminaComponent>(ent))
            _activity.Track(ent);

        if (ent.Comp.BodyRig == null)
            Fit(ent, null);
    }

    private void OnCopied(Entity<HumanoidAppearanceComponent> ent, ref SizeCopiedEvent args)
    {
        Apply(ent, _shape.Metrics(args.Source), ent.Comp.BodyRig != null);
    }

    /// <summary>Use the cached measurements of the rig or a species baseline for an ordinary profile.</summary>
    public void Fit(EntityUid uid, BodyRigData? rig)
    {
        if (LifeStage(uid) < EntityLifeStage.Initialized || !TryComp<HumanoidAppearanceComponent>(uid, out var appearance))
            return;

        var body = rig == null ? BodyMeasurements.Standard : BodyRigSize.Snapshot(rig);
        var frame = rig == null ? CharacterFrame.Standard(appearance.MarkingSet.GetForwardEnumerator()) : body.Frame;
        var scale = CharacterScale.Clamp(appearance.Width, appearance.Height, frame);
        if ((appearance.Width, appearance.Height) != scale)
        {
            (appearance.Width, appearance.Height) = scale;
            Dirty(uid, appearance);
            EnsureComp<ScaleVisualsComponent>(uid);
            _appearance.SetData(uid, ScaleVisuals.Scale, new Vector2(scale.Width, scale.Height), EnsureComp<AppearanceComponent>(uid));
        }

        var metrics = _cfg.GetCVar(BodyRigCVars.ShapeStats)
            ? body.Scale(scale) with { Density = WGBodyDensity.Validate(appearance.Density) }
            : CharacterSizeMetrics.Standard;
        Apply(uid, metrics, rig != null);
    }

    private void Apply(EntityUid uid, CharacterSizeMetrics metrics, bool custom)
    {
        var reset = !custom && metrics == CharacterSizeMetrics.Standard;
        if (reset && !HasComp<BodyRigShapeComponent>(uid))
            return;

        var shape = EnsureComp<BodyRigShapeComponent>(uid);
        if (!custom && shape.Closed != 0)
        {
            shape.Closed = 0;
            Dirty(uid, shape);
        }

        if (shape.Metrics != metrics)
        {
            // Replace only our share of the threshold, preserving species and trait modifiers.
            if (shape.Metrics.Stamina != metrics.Stamina && TryComp<StaminaComponent>(uid, out var stamina))
            {
                shape.BaseStamina ??= stamina.CritThreshold
                    - (CompOrNull<VigorComponent>(uid)?.StaminaBonus ?? 0f)
                    + (CompOrNull<LethargyComponent>(uid)?.StaminaPenalty ?? 0f);
                stamina.CritThreshold += shape.BaseStamina.Value * (metrics.Stamina - shape.Metrics.Stamina);
                Dirty(uid, stamina);
            }

            if (shape.Metrics.Stomach != metrics.Stomach)
                FitStomachs(uid, metrics.Stomach);

            SetFixtures((uid, shape), metrics);
            FitToughness((uid, shape), metrics);
            _shape.SetSize((uid, shape), metrics);
        }

        // Slot availability can change even when the new silhouette is identical.
        _barotrauma.WgRefresh(uid);
        if (reset)
            RemComp(uid, shape);
    }

    /// <summary>
    /// Sets what a body is hit in. One smaller than its species' fixture has that shrunk; one larger keeps it to move
    /// in, as it has to get through doors, and is hit in another around it.
    /// </summary>
    private void SetFixtures(Entity<BodyRigShapeComponent> ent, CharacterSizeMetrics metrics)
    {
        if (!TryComp<FixturesComponent>(ent, out var fixtures)
            || !fixtures.Fixtures.TryGetValue(BodyRigShapeSystem.BodyFixture, out var body)
            || body.Shape is not PhysShapeCircle circle)
        {
            return;
        }

        var own = circle.Radius / ent.Comp.Girth;
        var density = body.Density / ent.Comp.Heft;
        var hit = metrics.Radius(own);
        ent.Comp.Girth = Math.Min(1f, hit / own);
        ent.Comp.Heft = metrics.Mass / (ent.Comp.Girth * ent.Comp.Girth);
        _physics.SetRadius(ent, BodyRigShapeSystem.BodyFixture, body, circle, own * ent.Comp.Girth, fixtures);
        _physics.SetDensity(ent, BodyRigShapeSystem.BodyFixture, body, density * ent.Comp.Heft, manager: fixtures);

        _fixtures.DestroyFixture(ent, BodyRigShapeSystem.HitFixture, manager: fixtures);
        if (hit > own)
        {
            _fixtures.TryCreateFixture(ent,
                new PhysShapeCircle(hit),
                BodyRigShapeSystem.HitFixture,
                density: 0f,
                collisionLayer: BodyRigShapeSystem.HitLayer,
                manager: fixtures);
        }
    }
}
