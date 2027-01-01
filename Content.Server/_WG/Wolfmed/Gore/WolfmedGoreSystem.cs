using System.Linq;
using System.Numerics;
using Content.Server._WG.BloodColour;
using Content.Server._WG.BloodTrail;
using Content.Server._WG.Cleaning;
using Content.Server.Body.Components;
using Content.Server.Decals;
using Content.Shared._WG.Wolfmed.Gore;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Robust.Shared.Player;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Decals;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Content.Shared._WG.Liquids;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfmed.Gore;

/// <summary>
/// G1: the spray a hit throws off a body of flesh, and the mark it leaves where it lands. The spray is a
/// networked effect the client slides along the exact angle of the hit (FIX1); the landing is decided
/// here, once, at spawn time, and placed when the spray would have got there.
/// </summary>
/// <remarks>Nearby clients animate the spray. The server queues only the landing on a wall or floor.</remarks>
public sealed partial class WolfmedGoreSystem : EntitySystem
{
    [Dependency] private Content.Server._WG.Liquids.WGSeaSpillSystem _sea = default!;
    [Dependency] private Content.Server._WG.Liquids.WGSplashSystem _splash = default!;
    [Dependency] private Content.Server._WG.Liquids.WGCoatingSystem _coats = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private WGBloodColourSystem _bloodColour = default!;
    [Dependency] private WGDecalCleaningSystem _cleaning = default!;
    [Dependency] private WGBloodDecalSystem _bloodDecals = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private readonly List<PendingSplat> _pending = new();
    private readonly HashSet<Entity<WolfmedCleanableComponent>> _cleanablesOnTile = new();

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WolfmedBloodSplatComponent, EntParentChangedMessage>(OnSplatParentChanged);
    }

    /// <summary>A wall splat whose tile is gone falls off its grid; it goes instead of floating in space.</summary>
    private void OnSplatParentChanged(Entity<WolfmedBloodSplatComponent> ent, ref EntParentChangedMessage args)
    {
        if (args.OldParent != null && args.Transform.GridUid == null && !TerminatingOrDeleted(ent))
            QueueDel(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        if (_pending.Count == 0)
            return;

        var now = _timing.CurTime;
        for (var i = _pending.Count - 1; i >= 0; i--)
        {
            if (_pending[i].At > now)
                continue;

            Place(_pending[i]);
            _pending.RemoveAt(i);
        }
    }

    /// <summary>
    /// Throws a spray off <paramref name="body"/> and queues whatever it lands on. Returns null when the
    /// body has no blood to throw, which is the caller's cue to fall back to V4's mist.
    /// </summary>
    public WolfmedSprayEvent? TrySpawnSplatter(
        EntityUid body,
        WolfmedHitSplatterSpec spec,
        Vector2? direction,
        FixedPoint2 severity,
        WolfmedWoundSfxComponent? hit = null)
    {
        if (!spec.Enabled || spec.States.Count == 0 || TerminatingOrDeleted(body) ||
            GetBloodColor(body) is not { } color)
            return null;

        var xform = Transform(body);
        var grid = xform.GridUid;
        var angle = ResolveAngle(direction);
        var tiles = spec.GetDistance(severity);
        _coats.Stain(body, color, WGFinish.Blood, 0.085f * tiles);

        if ((grid ?? xform.MapUid) is not { } parent)
            return null;
        var origin = _transform.GetWorldPosition(xform);
        var spray = new WolfmedSprayEvent
        {
            Parent = GetNetEntity(parent),
            Origin = Vector2.Transform(origin, _transform.GetInvWorldMatrix(parent)),
            Angle = (float) angle.Theta,
            Distance = tiles,
            Color = color,
            State = _random.Pick(spec.States),
            Travel = (float) spec.Travel.TotalSeconds,
        };

        if (hit != null)
            StainAttacker(body, hit, spray);
        if (_sea.Bleed(parent, spray.Origin, color, tiles))
            return spray;
        // Keep the visual path fixed to the deck as the ship turns during flight.
        var rotation = _transform.GetWorldRotation(parent);
        spray.Angle = (float) (angle - rotation).Theta;
        spray.Return = (-rotation).RotateVec(spray.Return);
        if (grid is { } gridUid && TryComp(gridUid, out MapGridComponent? gridComp))
            Queue(spec, (gridUid, gridComp), body, spray);

        RaiseNetworkEvent(spray, Filter.Pvs(body));
        return spray;
    }

    /// <summary>Gloves catch contact blood. Close-range spray also reaches the outer layer.</summary>
    private void StainAttacker(EntityUid body, WolfmedWoundSfxComponent hit, WolfmedSprayEvent spray)
    {
        const WolfmedWoundCause shots = WolfmedWoundCause.Projectile | WolfmedWoundCause.Hitscan;
        var melee = (hit.Cause & WolfmedWoundCause.Melee) != 0;
        var unarmed = (hit.Cause & WolfmedWoundCause.Unarmed) != 0;
        if ((!melee && !unarmed && (hit.Cause & shots) == 0) ||
            hit.Attacker is not { } user || TerminatingOrDeleted(user))
            return;

        if (melee && hit.Weapon is { } weapon && weapon != body && weapon != user)
        {
            spray.Slash = hit.Slash;
            _coats.Stain(weapon, spray.Color, WGFinish.Blood, 0.24f * spray.Distance);
        }

        // Hitscan damage identifies the held gun as its origin.
        if (!HasComp<MobStateComponent>(user))
            user = Transform(user).ParentUid;
        if (user == body || !HasComp<MobStateComponent>(user) || TerminatingOrDeleted(user))
            return;

        var delta = _transform.GetWorldPosition(user) - _transform.GetWorldPosition(body);
        var distance = delta.Length();
        if (distance > 1.5f || !_interaction.InRangeUnobstructed(body, user, 1.5f))
            return;
        if (melee || unarmed)
        {
            var contact = (unarmed ? 0.18f : 0.08f) * spray.Distance;
            if (_inventory.TryGetSlotEntity(user, "gloves", out var gloves))
            {
                _coats.Stain(gloves.Value, spray.Color, WGFinish.Blood, contact);
                contact = 0.06f * spray.Distance;
            }
            _coats.Stain(user, spray.Color, WGFinish.Blood, contact);
        }
        else
        {
            if (Vector2.Dot(delta, new Angle(spray.Angle).ToVec()) > 0 ||
                spray.Distance < 2 && !_random.Prob(0.35f))
                return;
            _coats.Stain(user, spray.Color, WGFinish.Blood, 0.09f * spray.Distance);
        }
        spray.Return = delta;
    }

    /// <summary>
    /// Which way a hit was travelling, in world space, or null when nothing behind it says. A projectile
    /// answers with its own velocity; anything else with the line from where it was to the victim.
    /// </summary>
    public Vector2? GetHitDirection(EntityUid body, EntityUid? origin, EntityUid? tool)
    {
        if (TerminatingOrDeleted(body))
            return null;

        // A projectile is at the victim by the time it wounds, so its position says nothing; its velocity
        // is the line it came in on and already points away from whoever fired it.
        if (tool is { } projectile && !TerminatingOrDeleted(projectile) &&
            TryComp(projectile, out PhysicsComponent? physics) && physics.LinearVelocity.LengthSquared() > 0.01f)
        {
            // LinearVelocity is in the PARENT's frame. A bullet crossing a ship is parented to the ship, so on a
            // turned grid the raw vector points the wrong way by the grid's rotation. Turn it into world
            // orientation, but do not add the grid's own velocity: the line that matters is relative to the deck.
            var parent = Transform(projectile).ParentUid;
            return parent.IsValid()
                ? _transform.GetWorldRotation(parent).RotateVec(physics.LinearVelocity)
                : physics.LinearVelocity;
        }

        var target = _transform.GetMapCoordinates(body);
        for (var i = 0; i < 2; i++)
        {
            var source = i == 0 ? tool : origin;
            if (source is not { } uid || uid == body || TerminatingOrDeleted(uid))
                continue;

            var from = _transform.GetMapCoordinates(uid);
            if (from.MapId != target.MapId)
                continue;

            var away = target.Position - from.Position;
            if (away.LengthSquared() > 0.01f)
                return away;
        }

        return null;
    }

    /// <summary>The colour of whatever this body bleeds, the profile's own if it picked one, or null when it does not bleed at all.</summary>
    public Color? GetBloodColor(EntityUid body)
    {
        if (_bloodColour.GetColour(body) is { } own)
            return own;

        return TryComp(body, out BloodstreamComponent? bloodstream) &&
               _prototypes.TryIndex<ReagentPrototype>(bloodstream.BloodReagent, out var reagent)
            ? reagent.SubstanceColor
            : null;
    }

    /// <summary>
    /// Washes every cleanable Wolfmed splat off one tile, up to what the reagent can pay for. Returns the
    /// units spent. Called by the space cleaner tile reaction.
    /// </summary>
    public float CleanTile(EntityUid gridUid, MapGridComponent grid, Vector2i tile, float budget)
    {
        var spent = 0f;
        const float wallCost = 0.5f;
        foreach (var uid in _map.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (spent + wallCost > budget)
                break;
            if (HasBloodCoating(uid))
            {
                _coats.Wash(uid);
                spent += wallCost;
            }
        }
        FindCleanables(gridUid, grid, tile);

        foreach (var cleanable in _cleanablesOnTile)
        {
            if (spent + cleanable.Comp.CleanCost > budget)
                break;

            spent += cleanable.Comp.CleanCost;
            QueueDel(cleanable.Owner);
        }

        // Playtest 5: the floor half too, for a reagent that is no cleaner of decals in general (a mop's water). Only
        // blood goes (Wolfmed's splats and gibs, BloodTrail's prints), so a spilled cup never washes a mapper's paint.
        if (TryComp(gridUid, out DecalGridComponent? decalGrid))
        {
            foreach (var (index, decal) in _decals.GetDecalsIntersecting(gridUid, WashBounds(tile, grid), decalGrid).ToList())
            {
                if (!_cleaning.IsCleanable(decal) || !IsBloodDecal(decal.Id) || spent + DecalCleanCost > budget)
                    continue;

                _decals.RemoveDecal(gridUid, index, decalGrid);
                spent += DecalCleanCost;
            }
        }

        return spent;
    }

    /// <summary>Whether a mop can wash a blood coating or a mapped splat off this tile.</summary>
    public bool HasCleanables(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        foreach (var uid in _map.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (HasBloodCoating(uid))
                return true;
        }

        FindCleanables(gridUid, grid, tile);
        return _cleanablesOnTile.Count > 0;
    }

    private bool HasBloodCoating(EntityUid uid)
        => TryComp<WGCoatingComponent>(uid, out var coat) && coat.Own.Finish == WGFinish.Blood
            && !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    /// <summary>
    /// Gathers the cleanable entities on a tile, wherever on it they sit: a mapped one can be off its centre. One washed
    /// off already this tick is left out.
    /// </summary>
    private void FindCleanables(EntityUid gridUid, MapGridComponent grid, Vector2i tile)
    {
        _cleanablesOnTile.Clear();
        var centre = new EntityCoordinates(gridUid, (Vector2) tile + new Vector2(0.5f, 0.5f));
        _lookup.GetEntitiesInRange(centre, 0.75f, _cleanablesOnTile);
        _cleanablesOnTile.RemoveWhere(ent => TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent)
            || Transform(ent).GridUid != gridUid || _map.TileIndicesFor(gridUid, grid, Transform(ent).Coordinates) != tile);
    }

    /// <summary>The reach of one wash: the tile and half a tile around it, as CleanDecalsReaction has it.</summary>
    private Box2 WashBounds(Vector2i tile, MapGridComponent grid)
    {
        return _lookup.GetLocalBounds(tile, grid.TileSize).Enlarged(0.5f).Translated(new Vector2(-0.5f, -0.5f));
    }

    /// <summary>Every decal Wolfmed leaves starts with this: the floor splats and the gibs.</summary>
    public const string WolfmedDecalPrefix = "WGWolfmed";

    /// <summary>A decal blood left: Wolfmed's splats and gibs, or a footprint or drag mark.</summary>
    private static bool IsBloodDecal(string id)
    {
        return id.StartsWith(WolfmedDecalPrefix, StringComparison.Ordinal)
               || id.StartsWith(FootPrintsSystem.DecalPrefix, StringComparison.Ordinal);
    }

    /// <summary>Reagent units one Wolfmed decal costs to wash away, the same as CleanDecalsReaction charges.</summary>
    private const float DecalCleanCost = 0.25f;

    /// <summary>Trace from the actual impact position and save the first surface for the landing.</summary>
    private void Queue(WolfmedHitSplatterSpec spec, Entity<MapGridComponent> grid, EntityUid body, WolfmedSprayEvent spray)
    {
        var step = new Angle(spray.Angle).ToVec();
        var color = spray.Color;
        var size = grid.Comp.TileSize;
        var (landing, wall, reach, wings) = _splash.StainLine(grid, body, spray.Origin / size,
            step * spray.Distance, color, WGFinish.Blood, 0.065f * spray.Distance, spray.Slash);
        spray.Wings = wings * size;
        // Open space stops surface contact, but only a solid face clips the animation.
        spray.Distance = (wall ? reach : spray.Distance) * size;
        var target = wall ? _splash.Blocker(grid, landing) : null;
        if (wall && target == null)
            return;

        var offset = spray.Origin / size + step * reach - ((Vector2) landing + new Vector2(0.5f));
        _pending.Add(new PendingSplat(spec, grid.Owner, landing, target, -step, offset,
            color, _timing.CurTime + spec.Travel));
    }

    /// <summary>Do not paint a replacement wall or a door that opened during the flight.</summary>
    private void Place(PendingSplat splat)
    {
        if (!TryComp(splat.Grid, out MapGridComponent? grid))
            return;

        if (splat.Target is not { } wall)
        {
            PlaceFloor(splat, grid);
            return;
        }

        if (_splash.Blocker((splat.Grid, grid), splat.Tile) != wall)
            return;
        _coats.Stain(wall, splat.Color, WGFinish.Blood, 0.28f);
        _coats.Face(wall, splat.Normal);
    }

    private void PlaceFloor(PendingSplat splat, MapGridComponent grid)
    {
        if (splat.Spec.FloorDecals.Count == 0 ||
            _turf.IsSpace(_map.GetTileRef(splat.Grid, grid, splat.Tile)))
            return;

        // Decal coordinates are the lower corner. Count by centre so a jittered mark still owns its tile.
        var tile = (Vector2) splat.Tile;
        if (_decals.WGAtDecalLimit(splat.Grid, tile, 0.5f, splat.Spec.MaxPerTile, splat.Spec.FloorDecals,
                static (ids, decal) => decal.Cleanable && ids.Contains(decal.Id), square: true))
            return;

        // Vary the landing by a few native pixels. Keep quarter turns sharp on the pixel grid.
        var jitter = new Vector2(_random.Next(-3, 4), _random.Next(-3, 4));
        var pixels = Vector2.Clamp(splat.Offset * 12f + jitter, new Vector2(-7), new Vector2(7));
        var position = tile + new Vector2(MathF.Round(pixels.X), MathF.Round(pixels.Y)) / 32f;
        var art = _random.Pick(splat.Spec.FloorDecals);
        var tint = splat.Color.WithAlpha(_random.NextFloat(0.48f, 0.7f));
        var rotation = Angle.FromDegrees(90 * _random.Next(4));
        // The decal system rejects an anchor over space, even with its centre on the deck.
        if (_decals.TryAddDecal(art, new EntityCoordinates(splat.Grid, position), out var id, tint, rotation, cleanable: true) ||
            _decals.TryAddDecal(art, new EntityCoordinates(splat.Grid, tile), out id, tint, rotation, cleanable: true))
            _bloodDecals.Track(splat.Grid, id, tile + new Vector2(0.5f), tint);
    }

    /// <summary>
    /// FIX1: the exact world angle the spray leaves on, kept as an angle rather than snapped to a
    /// cardinal. Nothing usable behind the hit picks a random way.
    /// </summary>
    public Angle ResolveAngle(Vector2? direction) =>
        direction is { } vector && vector.LengthSquared() > 0.01f
            ? new Angle(vector)
            : _random.NextAngle();

    /// <summary>A spray still in the air, and what it will leave when it lands.</summary>
    private readonly record struct PendingSplat(
        WolfmedHitSplatterSpec Spec,
        EntityUid Grid,
        Vector2i Tile,
        EntityUid? Target,
        Vector2 Normal,
        Vector2 Offset,
        Color Color,
        TimeSpan At);
}
