using System.Numerics;
using Content.Server._Crescent.ShipShields;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.ShipModules;
using Content.Shared.Radiation.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipModules;

/// <summary>Runs the unshielded reactor: keeps a radiation source at the ship's largest generator, stronger the hotter the ship.</summary>
public sealed partial class WGUnshieldedReactorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ShipShieldsSystem _shields = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PlaceInterval = TimeSpan.FromSeconds(5);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipModuleActivatedEvent>(OnActivated);
        SubscribeLocalEvent<WGShipModuleDeactivatedEvent>(OnDeactivated);
        SubscribeLocalEvent<WGUnshieldedReactorComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnActivated(ref WGShipModuleActivatedEvent args)
    {
        if (args.Module.Effect is WGUnshieldedReactorEffect effect)
            EnsureComp<WGUnshieldedReactorComponent>(args.Grid).Effect = effect;
    }

    private void OnDeactivated(ref WGShipModuleDeactivatedEvent args)
    {
        if (args.Module.Effect is WGUnshieldedReactorEffect)
            RemComp<WGUnshieldedReactorComponent>(args.Grid);
    }

    private void OnShutdown(Entity<WGUnshieldedReactorComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Source is { } source && !TerminatingOrDeleted(source))
            QueueDel(source);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGUnshieldedReactorComponent>();
        while (query.MoveNext(out var grid, out var reactor))
        {
            if (now < reactor.NextUpdate)
                continue;

            reactor.NextUpdate = now + UpdateInterval;
            if (reactor.Source is not { } source || TerminatingOrDeleted(source))
            {
                reactor.Source = source = SpawnAttachedTo(reactor.Effect.Source, SourcePosition(grid));
                reactor.NextPlace = now + PlaceInterval;
            }
            else if (now >= reactor.NextPlace)
            {
                reactor.NextPlace = now + PlaceInterval;
                _transform.SetCoordinates(source, SourcePosition(grid));
            }

            var (heat, capacity) = _shields.GetWolfgateShipHeat(grid);
            if (TryComp<RadiationSourceComponent>(source, out var radiation))
            {
                radiation.Intensity = MathHelper.Lerp(reactor.Effect.ColdIntensity, reactor.Effect.HotIntensity,
                    capacity > 0f ? Math.Clamp(heat / capacity, 0f, 1f) : 0f);
            }
        }
    }

    /// <summary>Where a ship's largest generator stands; its helm, or the middle of the hull, on a ship with none.</summary>
    private EntityCoordinates SourcePosition(EntityUid grid)
    {
        Vector2? best = null;
        var most = 0f;
        var generators = EntityQueryEnumerator<PowerSupplierComponent, TransformComponent>();
        while (generators.MoveNext(out _, out var supplier, out var xform))
        {
            if (xform.GridUid != grid || xform.ParentUid != grid || supplier.MaxSupply <= most)
                continue;

            most = supplier.MaxSupply;
            best = xform.LocalPosition;
        }

        if (best == null)
        {
            var helms = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
            while (best == null && helms.MoveNext(out _, out _, out var xform))
            {
                if (xform.ParentUid == grid)
                    best = xform.LocalPosition;
            }
        }

        best ??= TryComp<MapGridComponent>(grid, out var hull) ? hull.LocalAABB.Center : Vector2.Zero;
        return new EntityCoordinates(grid, best.Value);
    }
}

/// <summary>An unshielded reactor running on a ship's grid.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGUnshieldedReactorComponent : Component
{
    [ViewVariables]
    public WGUnshieldedReactorEffect Effect = new();

    /// <summary>The radiation source at the generator.</summary>
    [ViewVariables]
    public EntityUid? Source;

    [ViewVariables]
    public TimeSpan NextUpdate;

    /// <summary>When the source next moves to whatever the largest generator is by then.</summary>
    [ViewVariables]
    public TimeSpan NextPlace;
}
