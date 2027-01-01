using System.Numerics;
using Content.Server.NPC.Components;
using Content.Server.NPC.Systems;
using Content.Shared._WG.Liquids;
using Content.Shared.Damage;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.NPC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Liquids;

/// <summary>Restricts native marine animals to swimmable terrain.</summary>
[RegisterComponent]
public sealed partial class WGAquaticComponent : Component
{
    [DataField] public bool Predator;
    [DataField] public float MinDepth = 0.25f;
    internal Vector2 Heading;
    internal TimeSpan NextTurn;
    internal TimeSpan NextBreath;
    internal TimeSpan NextDepthCheck;
    internal EntityUid LastGrid;
    internal Vector2i LastCell;
}

/// <summary>Blend local swimming with NPC combat steering before the mover runs.</summary>
public sealed partial class WGAquaticSystem : EntitySystem
{
    [Dependency] private WGLiquidSystem _water = default!;
    [Dependency] private WGSeaSpillSystem _sea = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    private readonly HashSet<Entity<MobStateComponent>> _near = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(NPCSteeringSystem));
        UpdatesBefore.Add(typeof(SharedPhysicsSystem));
    }

    /// <summary>Flying space carp parents ignore floor contact, so sample the actual liquid directly.</summary>
    public float Depth(EntityUid grid, Vector2i cell)
    {
        if (!TryComp<MapGridComponent>(grid, out var map) || !_map.TryGetTile(map, cell, out var tile) || tile.IsEmpty)
            return 0;
        var depth = _turf.GetContentTileDefinition(tile).WGBedDepth;
        if (depth > 0)
            return depth;
        var column = _water.At(grid, cell, tile);
        return column.Frozen ? 0f : column.Depth;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<WGAquaticComponent, InputMoverComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var fish, out var mover, out var xf))
        {
            if (xf.ParentUid != xf.GridUid || !_mobs.IsAlive(uid))
                continue;
            var grid = xf.ParentUid;
            var pos = xf.LocalPosition;
            var cell = pos.Floored();
            var active = HasComp<ActiveNPCComponent>(uid) || HasComp<ActorComponent>(uid);
            if (!active && grid == fish.LastGrid && cell == fish.LastCell && _time.CurTime < fish.NextDepthCheck)
                continue;
            fish.LastGrid = grid;
            fish.LastCell = cell;
            fish.NextDepthCheck = _time.CurTime + TimeSpan.FromSeconds(0.5);
            var depth = Depth(grid, cell);
            if (depth < 0.2f)
            {
                mover.CurTickSprintMovement = mover.CurTickWalkMovement = Vector2.Zero;
                mover.LastInputTick = _time.CurTick;
                if (_time.CurTime >= fish.NextBreath)
                {
                    fish.NextBreath = _time.CurTime + TimeSpan.FromSeconds(3);
                    _damage.TryChangeDamage(uid, new DamageSpecifier { DamageDict = { ["Asphyxiation"] = 4 } });
                }
                continue;
            }
            if (!active || HasComp<ActorComponent>(uid))
                continue;

            if (_time.CurTime >= fish.NextTurn)
            {
                fish.NextTurn = _time.CurTime + TimeSpan.FromSeconds(_random.NextFloat(0.35f, 0.65f));
                fish.Heading = ChooseHeading(fish, xf);
            }
            var chasing = fish.Predator && HasComp<NPCMeleeCombatComponent>(uid);
            var heading = chasing ? mover.CurTickSprintMovement : fish.Heading;
            var minimum = Math.Min(depth, fish.MinDepth);
            if (heading != Vector2.Zero && !Clear(grid, pos, heading, minimum))
            {
                // Turn before reaching the edge. External impulses and pulling can still beach a fish.
                heading = -heading;
                if (!Clear(grid, pos, heading, minimum))
                    heading = Vector2.Zero;
                fish.Heading = heading;
                fish.NextTurn = _time.CurTime + TimeSpan.FromSeconds(0.25);
            }
            mover.CurTickWalkMovement = Vector2.Zero;
            mover.CurTickSprintMovement = heading;
            mover.LastInputTick = _time.CurTick;
        }
    }

    private bool Clear(EntityUid grid, Vector2 pos, Vector2 heading, float minimum)
    {
        var next = pos + Vector2.Normalize(heading) * 0.65f;
        if (next.Floored() == pos.Floored())
            return true;
        if (Depth(grid, next.Floored()) < minimum)
            return false;
        var world = Vector2.Transform(next, _transform.GetWorldMatrix(grid));
        return _map.TryFindGridAt(Transform(grid).MapID, world, out var at, out _) && at == grid;
    }

    private Vector2 ChooseHeading(WGAquaticComponent fish, TransformComponent xf)
    {
        var grid = xf.ParentUid;
        var pos = xf.LocalPosition;
        if (fish.Predator)
        {
            if (_sea.Scent(grid, pos) is { } blood && Vector2.DistanceSquared(blood, pos) > 0.36f)
                return Vector2.Normalize(blood - pos) * 0.8f;
        }
        else
        {
            _near.Clear();
            _lookup.GetEntitiesInRange(xf.Coordinates, 3f, _near, LookupFlags.Dynamic);
            var away = Vector2.Zero;
            foreach (var (uid, _) in _near)
            {
                if (HasComp<WGAquaticComponent>(uid) || Transform(uid).ParentUid != grid || !_mobs.IsAlive(uid))
                    continue;
                var delta = pos - Transform(uid).LocalPosition;
                away += delta / Math.Max(0.1f, delta.LengthSquared());
            }
            if (away.LengthSquared() > 0.01f)
                return Vector2.Normalize(away);
        }

        var angle = fish.Heading == Vector2.Zero ? _random.NextAngle() :
            fish.Heading.ToAngle() + Angle.FromDegrees(_random.NextFloat(-45f, 45f));
        return angle.ToVec() * (fish.Predator ? 0.46f : 0.32f);
    }
}
