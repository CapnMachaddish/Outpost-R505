using System.Numerics;
using Content.Shared._Crescent.Hardpoints;
using Content.Shared._WG.Weapons;
using Content.Shared.Construction.Components;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._WG.Weapons;

/// <summary>
/// Lets a crowbar lever a loose ship gun, such as one wedged in a wall, onto a clear tile near the user. Only for a gun a
/// wrench could unbolt and that is already unbolted, and never onto another ship than the one it lies on.
/// </summary>
public sealed partial class WGLooseShipGunSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string Prying = "Prying";
    private const float Delay = 5f;

    /// <summary>How many tiles from the user a gun can be put, enough to clear the user with the widest guns.</summary>
    private const int PlaceRing = 2;
    private const float PlaceReach = 2.9f;
    private const float UserRadius = 0.35f;
    private const float Touch = 0.05f;

    private readonly HashSet<EntityUid> _inBox = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HardpointAnchorableOnlyComponent, InteractUsingEvent>(OnInteractUsing);
        // A gun stuck inside a wall is out of ordinary reach, which stops at the wall.
        SubscribeLocalEvent<HardpointAnchorableOnlyComponent, RangedInteractEvent>(OnRangedInteract);
        SubscribeLocalEvent<HardpointAnchorableOnlyComponent, WGShipGunFreedDoAfterEvent>(OnFreed);
    }

    private void OnInteractUsing(Entity<HardpointAnchorableOnlyComponent> ent, ref InteractUsingEvent args)
    {
        if (!args.Handled)
            args.Handled = StartFreeing(ent, args.User, args.Used);
    }

    private void OnRangedInteract(Entity<HardpointAnchorableOnlyComponent> ent, ref RangedInteractEvent args)
    {
        if (!args.Handled)
            args.Handled = StartFreeing(ent, args.UserUid, args.UsedUid);
    }

    /// <summary>Starts levering a gun free. False if the tool or the gun is not for this.</summary>
    private bool StartFreeing(EntityUid gun, EntityUid user, EntityUid used)
    {
        if (!TryComp<ToolComponent>(used, out var tool)
            || !_tool.HasQuality(used, Prying, tool)
            || Transform(gun).Anchored
            || !CanReach(gun, user))
            return false;

        if (!CanFree(gun, user, used) || FindPlace(gun, user) == null)
            return true;

        // No target: the do-after would check the way to it and stop at the wall the gun is stuck in.
        var doAfter = new DoAfterArgs(EntityManager, user, Delay / tool.SpeedModifier, new WGShipGunFreedDoAfterEvent(), gun, used: used)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true,
        };
        if (_doAfter.TryStartDoAfter(doAfter))
            _tool.PlayToolSound(used, tool, null);

        return true;
    }

    /// <summary>
    /// Whether the user can reach a gun's centre, past the gun and what is anchored on the tile its centre is in: a gun shut
    /// in a wall has no part outside it. A wall the gun only overlaps still counts, so it can't be reached from behind one.
    /// </summary>
    private bool CanReach(EntityUid gun, EntityUid user)
    {
        var xform = Transform(gun);
        var around = new HashSet<EntityUid> { gun };
        if (xform.GridUid is { } gridUid && TryComp<MapGridComponent>(gridUid, out var grid))
        {
            var anchored = _map.GetAnchoredEntities(gridUid, grid, _map.TileIndicesFor(gridUid, grid, xform.Coordinates));
            while (anchored.MoveNext(out var uid))
            {
                around.Add(uid.Value);
            }
        }

        return _interaction.InRangeUnobstructed(user, _transform.GetMapCoordinates(gun), predicate: around.Contains);
    }

    private void OnFreed(Entity<HardpointAnchorableOnlyComponent> ent, ref WGShipGunFreedDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } tool)
            return;

        args.Handled = true;
        TryFree(ent, args.User, tool);
    }

    /// <summary>Moves a loose gun to a clear tile near the user, if they may and there is one.</summary>
    public bool TryFree(EntityUid gun, EntityUid user, EntityUid tool)
    {
        if (!CanReach(gun, user) || !CanFree(gun, user, tool) || FindPlace(gun, user) is not { } place)
            return false;

        if (TryComp<PullableComponent>(gun, out var pullable) && pullable.BeingPulled)
            _pulling.TryStopPull(gun, pullable);

        _transform.SetCoordinates(gun, Transform(gun), place.Coordinates, place.Rotation);
        _physics.SetLinearVelocity(gun, Vector2.Zero);
        _physics.SetAngularVelocity(gun, 0f);
        return true;
    }

    /// <summary>The rule for unbolting a gun: it has to be one a wrench unbolts, and nothing may refuse the attempt.</summary>
    private bool CanFree(EntityUid gun, EntityUid user, EntityUid tool)
    {
        if (Transform(gun).Anchored || _containers.IsEntityInContainer(gun) || !TryComp<AnchorableComponent>(gun, out var anchorable))
            return false;

        var flags = anchorable.Flags;
        if ((flags & AnchorableFlags.Unanchorable) == 0)
            return false;

        var attempt = new UnanchorAttemptEvent(user, tool);
        RaiseLocalEvent(gun, attempt);
        return !attempt.Cancelled;
    }

    /// <summary>
    /// Where to put a gun: the clear tile near the user that is nearest to it, with room for the whole gun, or null with a
    /// popup. It is on the grid the gun lies on; only a gun adrift in space comes onto the user's.
    /// </summary>
    private (EntityCoordinates Coordinates, Angle Rotation)? FindPlace(EntityUid gun, EntityUid user)
    {
        if (Transform(user).GridUid is not { } gridUid
            || !TryComp<MapGridComponent>(gridUid, out var grid)
            || Transform(gun).GridUid is { } on && on != gridUid)
        {
            _popup.PopupEntity(Loc.GetString("wg-loose-ship-gun-other-grid"), gun, user);
            return null;
        }

        var rotation = _transform.GetWorldRotation(gun) - _transform.GetWorldRotation(gridUid);
        var bounds = Bounds(gun, rotation);
        var gunPos = _transform.GetWorldPosition(gun);
        var userPos = Vector2.Transform(_transform.GetWorldPosition(user), _transform.GetInvWorldMatrix(gridUid));
        var userTile = _map.TileIndicesFor(gridUid, grid, Transform(user).Coordinates);
        EntityCoordinates? best = null;
        var bestDistance = float.MaxValue;
        for (var x = -PlaceRing; x <= PlaceRing; x++)
        {
            for (var y = -PlaceRing; y <= PlaceRing; y++)
            {
                if (x == 0 && y == 0)
                    continue;

                var coordinates = _map.GridTileToLocal(gridUid, grid, userTile + new Vector2i(x, y));
                var distance = (_transform.ToMapCoordinates(coordinates).Position - gunPos).LengthSquared();
                if (distance >= bestDistance
                    || !HasRoom((gridUid, grid), gun, bounds.Translated(coordinates.Position), userPos)
                    || !_interaction.InRangeUnobstructed(user, coordinates, PlaceReach))
                    continue;

                best = coordinates;
                bestDistance = distance;
            }
        }

        if (best is { } place)
            return (place, rotation);

        _popup.PopupEntity(Loc.GetString("wg-loose-ship-gun-no-room"), gun, user);
        return null;
    }

    /// <summary>The box around a gun's body, about its centre.</summary>
    private Box2 Bounds(EntityUid gun, Angle rotation)
    {
        var bounds = new Box2();
        if (!TryComp<FixturesComponent>(gun, out var fixtures))
            return bounds;

        var pose = new Transform(Vector2.Zero, rotation);
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            for (var child = 0; fixture.Hard && child < fixture.Shape.ChildCount; child++)
            {
                bounds = bounds.Union(fixture.Shape.ComputeAABB(pose, child));
            }
        }

        return bounds;
    }

    /// <summary>Whether a gun fits in a box on a grid: floor under all of it, and neither a machine or wall nor the user in it.</summary>
    private bool HasRoom(Entity<MapGridComponent> grid, EntityUid gun, Box2 box, Vector2 user)
    {
        if (box.Enlarged(UserRadius).Contains(user))
            return false;

        // Touching what stands beside it is fine.
        box = box.Enlarged(-Touch);
        float size = grid.Comp.TileSize;
        for (var x = (int) MathF.Floor(box.Left / size); x <= (int) MathF.Floor(box.Right / size); x++)
        {
            for (var y = (int) MathF.Floor(box.Bottom / size); y <= (int) MathF.Floor(box.Top / size); y++)
            {
                if (_map.GetTileRef(grid, grid.Comp, new Vector2i(x, y)).Tile.IsEmpty)
                    return false;
            }
        }

        _inBox.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid, box, _inBox, LookupFlags.Dynamic | LookupFlags.Static);
        foreach (var uid in _inBox)
        {
            if (uid != gun
                && TryComp<PhysicsComponent>(uid, out var body)
                && body.CanCollide
                && body.Hard
                && (body.CollisionLayer & (int) CollisionGroup.MachineMask) != 0)
                return false;
        }

        return true;
    }
}
