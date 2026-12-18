using System.Numerics;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Explosion.Components;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Shared.Explosion.Components;
using Content.Shared.Explosion.Components.OnTrigger;
using Content.Shared.Flash.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Containers;

namespace Content.Server._WG.Numob;

public sealed partial class MobHazardSystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private NumobSystem _ai = default!;

    /// <summary>How loud a flashbang, pellet, smoke or gas grenade going off is to a mob's hearing.</summary>
    private const float GrenadeSound = 2f;

    private static readonly TimeSpan BlastRefresh = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan BlastWarnEvery = TimeSpan.FromSeconds(1);

    private readonly Dictionary<EntityUid, TimeSpan> _primed = new();

    /// <summary>Primed grenades that make no explosion, and where each was last. Heard when they go off.</summary>
    private readonly Dictionary<EntityUid, MapCoordinates> _quiet = new();
    private readonly List<EntityUid> _quietGone = new();
    private readonly List<(EntityUid Grid, Vector2 Position, float Range)> _loose = new();
    private readonly List<EntityUid> _primedGone = new();
    private readonly List<(EntityUid Uid, TimeSpan Warn)> _primedWarned = new();
    private TimeSpan _nextBlast;

    private void InitializeExplosives()
    {
        SubscribeLocalEvent<ExplosiveComponent, ActiveTimerTriggerEvent>(OnPrimed);
        SubscribeLocalEvent<FlashOnTriggerComponent, ActiveTimerTriggerEvent>(OnFlashPrimed);
        SubscribeLocalEvent<ProjectileGrenadeComponent, ActiveTimerTriggerEvent>(OnPelletsPrimed);
        SubscribeLocalEvent<SmokeOnTriggerComponent, ActiveTimerTriggerEvent>(OnSmokePrimed);
    }

    private void OnPrimed(Entity<ExplosiveComponent> ent, ref ActiveTimerTriggerEvent args)
    {
        _primed.TryAdd(ent, TimeSpan.Zero);
    }

    // A flashbang or a pellet grenade is run from like an explosive. Smoke and gas are only heard.
    private void OnFlashPrimed(Entity<FlashOnTriggerComponent> ent, ref ActiveTimerTriggerEvent args)
    {
        _primed.TryAdd(ent, TimeSpan.Zero);
        NoteQuiet(ent);
    }

    private void OnPelletsPrimed(Entity<ProjectileGrenadeComponent> ent, ref ActiveTimerTriggerEvent args)
    {
        _primed.TryAdd(ent, TimeSpan.Zero);
        NoteQuiet(ent);
    }

    private void OnSmokePrimed(Entity<SmokeOnTriggerComponent> ent, ref ActiveTimerTriggerEvent args)
    {
        NoteQuiet(ent);
    }

    private void NoteQuiet(EntityUid uid)
    {
        // A real explosion is heard through the explosion itself.
        if (!HasComp<ExplosiveComponent>(uid))
            _quiet.TryAdd(uid, _transform.GetMapCoordinates(uid));
    }

    /// <summary>Follows each primed grenade that makes no explosion, and has mobs hear it when it goes off.</summary>
    private void UpdateQuiet()
    {
        if (_quiet.Count == 0)
            return;

        // Overwriting a value doesn't break the enumeration; the gone are heard after it, as hearing may prime more.
        _quietGone.Clear();
        foreach (var uid in _quiet.Keys)
        {
            if (TerminatingOrDeleted(uid) || !HasComp<ActiveTimerTriggerComponent>(uid))
                _quietGone.Add(uid);
            else
                _quiet[uid] = _transform.GetMapCoordinates(uid);
        }

        foreach (var uid in _quietGone)
        {
            _quiet.Remove(uid, out var last);
            if (last.MapId != MapId.Nullspace)
                _senses.Hear(last, uid, GrenadeSound, true);
        }
    }

    /// <summary>How far the grenade itself reaches: its flash, or the radius of its explosion.</summary>
    private float Reach(EntityUid uid)
    {
        var reach = CompOrNull<FlashOnTriggerComponent>(uid)?.Range ?? 0f;
        if (TryComp<ExplosiveComponent>(uid, out var explosive) && explosive.IntensitySlope > 0f)
        {
            reach = MathF.Max(reach, _explosion.IntensityToRadius(explosive.TotalIntensity,
                explosive.IntensitySlope, explosive.MaxIntensity));
        }

        return reach;
    }

    /// <summary>Whether the mob's move ends in a primed blast, or leads into one from outside it.</summary>
    private bool WalksIntoBlast(EntityUid uid, MobHazardComponent hazard, TransformComponent xform)
    {
        if (!TryComp<NPCSteeringComponent>(uid, out var steering)
            || xform.GridUid is not { } grid
            || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        if (steering.Coordinates.EntityId == grid
            && InBlast(hazard, grid, _map.CoordinatesToTile(grid, gridComp, steering.Coordinates)))
            return true;

        // A mob already inside has to cross the blast to get out.
        if (InBlast(hazard, grid, _map.CoordinatesToTile(grid, gridComp, xform.Coordinates)))
            return false;

        foreach (var node in steering.CurrentPath)
        {
            if (node.Coordinates.EntityId == grid
                && InBlast(hazard, grid, _map.CoordinatesToTile(grid, gridComp, node.Coordinates)))
                return true;
        }

        return false;
    }

    /// <summary>Whether the tile is within the mob's blast range of a primed explosive lying loose.</summary>
    private bool InBlast(MobHazardComponent mob, EntityUid grid, Vector2i tile)
    {
        if (!mob.Explosives || _loose.Count == 0)
            return false;

        var centre = new Vector2(tile.X + 0.5f, tile.Y + 0.5f);
        foreach (var (looseGrid, position, reach) in _loose)
        {
            // A grenade's own reach can be wider than the mob's blast range, so the wider of the two counts.
            var range = MathF.Max(mob.BlastRange, reach);
            if (looseGrid == grid && (position - centre).LengthSquared() <= range * range)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Tracks where each primed explosive lies loose, and has the mobs that know explosives plan again.
    /// </summary>
    private void UpdateExplosives(TimeSpan now)
    {
        if (_primed.Count == 0 && _loose.Count == 0 && _quiet.Count == 0 || now < _nextBlast)
            return;

        _nextBlast = now + BlastRefresh;
        UpdateQuiet();
        _loose.Clear();
        _primedGone.Clear();
        _primedWarned.Clear();
        foreach (var (uid, warn) in _primed)
        {
            if (TerminatingOrDeleted(uid) || !HasComp<ActiveTimerTriggerComponent>(uid))
            {
                _primedGone.Add(uid);
                continue;
            }

            // One still in a hand counts for nothing, or the mob about to throw it would run from it.
            var xform = Transform(uid);
            if (_container.IsEntityInContainer(uid) || xform.GridUid is not { } grid)
                continue;

            var map = _transform.GetMapCoordinates(uid, xform);
            var reach = Reach(uid);
            _loose.Add((grid, _transform.ToCoordinates(grid, map).Position, reach));
            if (now < warn)
                continue;

            _primedWarned.Add((uid, now + BlastWarnEvery));
            var query = EntityQueryEnumerator<MobHazardComponent, MobSensesComponent, TransformComponent>();
            while (query.MoveNext(out var near, out var hazard, out var senses, out var nearXform))
            {
                if (!hazard.Explosives || nearXform.MapID != map.MapId)
                    continue;

                var range = MathF.Max(hazard.BlastRange, reach);
                var distance = (_transform.GetMapCoordinates(near, nearXform).Position - map.Position).Length();
                if (distance > range + hazard.EscapeRange)
                    continue;

                if (distance <= range)
                    senses.Rethink = true;

                // A move picked before the grenade landed, or against where it was before it slid, is given up.
                if (!WalksIntoBlast(near, hazard, nearXform) || !TryComp<HTNComponent>(near, out var htn))
                    continue;

                _htn.ShutdownPlan(htn);
                senses.Rethink = true;
                _ai.Log(near, MobDecisionKind.BlastDrop, _transform.GetMapCoordinates(near, nearXform));
            }
        }

        foreach (var (uid, warn) in _primedWarned)
        {
            _primed[uid] = warn;
        }

        foreach (var uid in _primedGone)
        {
            _primed.Remove(uid);
        }
    }
}
