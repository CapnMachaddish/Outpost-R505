using System.Numerics;
using Content.Server.NPC.Components;
using Content.Shared.Movement.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server.NPC.Systems;

/// <summary>Server cvars for NPC steering.</summary>
[CVarDefs]
public sealed class WGSteeringCVars
{
    /// <summary>
    /// Most ticks a walking NPC keeps the list of bodies near it before it looks them up again; it also does once it has
    /// walked half a metre. 1 looks them up every tick, as upstream does.
    /// </summary>
    public static readonly CVarDef<int> LookupTicks =
        CVarDef.Create("wg.npc.steer_lookup_ticks", 4, CVar.SERVERONLY);
}

/// <summary>
/// Keeps the bodies a walking NPC steers round for a few ticks. The lookup reaches further than the NPC walks meanwhile,
/// and where each one is against the NPC is still worked out every tick.
/// </summary>
public sealed partial class NPCSteeringSystem
{
    /// <summary>How much further than needed a kept lookup reaches, and how far an NPC may walk on it, in metres.</summary>
    private const float WgLookupSlack = 0.5f;

    private readonly List<EntityUid> _wgNearby = new();

    /// <summary>The NPCs steering this tick.</summary>
    private readonly List<(EntityUid Uid, NPCSteeringComponent Steering, InputMoverComponent Mover, TransformComponent Xform)> _wgSteering = new();
    private int _wgLookupTicks;

    private void WgInitializeNearby()
    {
        Subs.CVar(_configManager, WGSteeringCVars.LookupTicks, value => _wgLookupTicks = value, true);
    }

    /// <summary>
    /// The bodies whose bounds come into the square of the radius round an NPC and that it could collide with. Good until
    /// the next call.
    /// </summary>
    private List<EntityUid> WgBodiesNear(EntityUid uid, NPCSteeringComponent steering, TransformComponent xform,
        Vector2 worldPos, float radius, int layer, int mask)
    {
        var tick = _timing.CurTick.Value;
        var kept = tick < steering.WgNearbyUntil
            && steering.WgNearbyParent == xform.ParentUid
            && steering.WgNearbyRadius >= radius
            && (xform.LocalPosition - steering.WgNearbyAt).LengthSquared() <= WgLookupSlack * WgLookupSlack;

        if (!kept)
        {
            steering.WgNearbyUntil = tick + (uint) Math.Max(1, _wgLookupTicks);
            steering.WgNearbyParent = xform.ParentUid;
            steering.WgNearbyAt = xform.LocalPosition;
            steering.WgNearbyRadius = radius;
            steering.WgNearby.Clear();

            var slack = _wgLookupTicks > 1 ? WgLookupSlack : 0f;
            var ents = _entSetPool.Get();
            _lookup.GetEntitiesInRange(uid, radius + slack, ents,
                LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Approximate);
            foreach (var ent in ents)
            {
                if (!_physicsQuery.TryGetComponent(ent, out var body)
                    || (mask & body.CollisionLayer) == 0x0 && (layer & body.CollisionMask) == 0x0
                    || !_xformQuery.TryGetComponent(ent, out var other))
                    continue;

                // Bounds of what stands still on the same ground are kept in its frame; the rest are read each tick.
                var still = body.BodyType == BodyType.Static && other.ParentUid == xform.ParentUid;
                Box2? bounds = still ? _lookup.GetAABBNoContainer(ent, other.LocalPosition, other.LocalRotation) : null;
                steering.WgNearby.Add((ent, bounds));
            }

            _entSetPool.Return(ents);
        }

        _wgNearby.Clear();
        foreach (var (ent, bounds) in steering.WgNearby)
        {
            var box = bounds;
            if (box == null)
            {
                if (!_xformQuery.TryGetComponent(ent, out var other) || other.MapID != xform.MapID)
                    continue;

                if (other.ParentUid != xform.ParentUid)
                {
                    // On other ground, whose square lies at another angle, so it gets the circle round any such square.
                    var apart = _lookup.GetWorldAABB(ent, other).ClosestPoint(worldPos) - worldPos;
                    if (apart.LengthSquared() <= 2f * radius * radius)
                        _wgNearby.Add(ent);

                    continue;
                }

                box = _lookup.GetAABBNoContainer(ent, other.LocalPosition, other.LocalRotation);
            }

            // The square an approximate lookup searches, corners included; how near the bodies come is measured after.
            var offset = Vector2.Abs(box.Value.ClosestPoint(xform.LocalPosition) - xform.LocalPosition);
            if (offset.X <= radius && offset.Y <= radius)
                _wgNearby.Add(ent);
        }

        return _wgNearby;
    }
}