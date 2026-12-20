using System.Numerics;
using Content.Shared._WG.Vehicles.Weapons;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Projectiles;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Liquids;

/// <summary>A sealed dose carried by the round until the first collision or the aimed point.</summary>
[RegisterComponent]
public sealed partial class WGChemicalGlobComponent : Component
{
    internal Solution? Payload;
}

/// <summary>One direct touch and a grid-local splash share the actual contents of each shot.</summary>
public sealed partial class WGChemicalProjectorSystem : EntitySystem
{
    [Dependency] private WGSplashSystem _splash = default!;
    [Dependency] private WGCoatingSystem _coats = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGChemicalGlobComponent, ProjectileHitEvent>(OnHit);
        SubscribeLocalEvent<WGChemicalGlobComponent, ProjectileFixedDistanceStopEvent>(OnStop);
    }

    private void OnHit(Entity<WGChemicalGlobComponent> ent, ref ProjectileHitEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Release(ent, args.Target, args.Shooter);
    }

    private void OnStop(Entity<WGChemicalGlobComponent> ent, ref ProjectileFixedDistanceStopEvent args)
    {
        Release(ent, null, CompOrNull<ProjectileComponent>(ent)?.Shooter);
    }

    private void Release(Entity<WGChemicalGlobComponent> ent, EntityUid? hit, EntityUid? shooter)
    {
        // A swept collision also raises a stop event. Touch reactions can cause nested impacts.
        var dose = ent.Comp.Payload;
        ent.Comp.Payload = null;
        QueueDel(ent);
        if (dose == null || dose.Volume <= 0)
            return;

        var position = Transform(ent).Coordinates;
        if (shooter is { } user && TerminatingOrDeleted(user))
            shooter = null;
        if (hit is { } target && !TerminatingOrDeleted(target))
        {
            var face = Vector2.Zero;
            var xf = Transform(target);
            if (xf.Anchored && xf.GridUid is { } grid && TryComp<MapGridComponent>(grid, out var map))
            {
                // Start runoff on the struck side of a wall, even if the round entered its tile.
                var cell = _map.TileIndicesFor(grid, map, xf.Coordinates);
                if (_splash.Blocker((grid, map), cell) == target)
                {
                    var centre = _map.GridTileToLocal(grid, map, cell);
                    var delta = _transform.WithEntityId(position, grid).Position - centre.Position;
                    if (delta.LengthSquared() > 0.0001f)
                    {
                        var side = Math.Abs(delta.X) > Math.Abs(delta.Y)
                            ? new Vector2(Math.Sign(delta.X), 0)
                            : new Vector2(0, Math.Sign(delta.Y));
                        position = centre.Offset(side * (0.55f * map.TileSize));
                        face = side;
                    }
                }
            }

            var direct = dose.SplitSolution(FixedPoint2.FromCents(dose.Volume.Value * 7 / 10));
            // Only the unbroken jet has enough pressure to scour the surface.
            if (direct.Volume == direct.GetTotalPrototypeQuantity("Water"))
                _coats.Wash(target, direct.Volume.Float() * 0.17f);
            _splash.Contact(shooter, target, direct, ent.Owner);
            if (!TerminatingOrDeleted(target))
                _coats.PressureBurn(target, direct);
            if (face != Vector2.Zero && !TerminatingOrDeleted(target))
                _coats.Face(target, face);
        }

        _splash.TryImpact(ent, position, dose, shooter, false, out _, out _, true, hit);
    }
}
