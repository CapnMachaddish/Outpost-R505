using System.Linq;
using Content.Shared._WG.ShipShields; // WOLFGATE(ShipShields)
using Content.Shared._WG.Weapons.Ranged.Systems; // WOLFGATE(Weapons)
using Content.Shared._Mono.Weapons.Hitscan.Components;
using Content.Shared.Administration.Logs;
using Content.Shared.Damage.Components;
using Content.Shared.Database;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Robust.Shared.Containers;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Utility;

namespace Content.Shared._Mono.Weapons.Hitscan.Systems;

public sealed partial class HitscanMultiRaycastSystem : EntitySystem
{
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private ISharedAdminLogManager _log = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGOwnHullBeamSystem _ownHull = default!; // WOLFGATE(Weapons)
    [Dependency] private Robust.Shared.Network.INetManager _net = default!; // WOLFGATE(Weapons)

    [Dependency] private EntityQuery<PhysicsComponent> _physicQuery = default!;
    [Dependency] private SharedContainerSystem _container = default!; // WOLFGATE(Weapons)

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HitscanMultiRaycastComponent, HitscanTraceEvent>(OnHitscanFired);
    }

    private void OnHitscanFired(Entity<HitscanMultiRaycastComponent> ent, ref HitscanTraceEvent args)
    {
        var shooter = args.Shooter ?? args.Gun;
        var mapCords = _transform.ToMapCoordinates(args.FromCoordinates);
        var ray = new CollisionRay(mapCords.Position, args.ShotDirection, (int) ent.Comp.CollisionMask);
        var rayCastResults = _physics.IntersectRay(mapCords.MapId, ray, ent.Comp.MaxDistance, shooter, false);
        // WOLFGATE(ShipShields): shield fixtures are resolved against the visible perimeter
        rayCastResults = rayCastResults.Where(hit => !HasComp<WGShipShieldVisualsComponent>(hit.HitEntity));
        rayCastResults = _ownHull.SiftBeam(rayCastResults, args.Gun, args.Shooter); // WOLFGATE(Weapons): a ship gun's beam passes through its own ship
        rayCastResults = EntityManager.System<Content.Shared._WG.RaceResomi.ShoulderSeat.WGShoulderPerchRulesSystem>().SiftBeam(rayCastResults, shooter, args.Target); // WOLFGATE(RaceResomi): a beam starts inside whoever rides on its shooter
        var hitDistances = new Dictionary<EntityUid, float>(); // WOLFGATE(ShipShields)
        var shooterInContainer = _container.IsEntityOrParentInContainer(shooter); // WOLFGATE(Weapons)
        // WOLFGATE(Weapons): okay the rabbit was right here too, reflections should reflect
        var hitEntities = new HashSet<EntityUid>();
        var hitCount = 0;
        var latestDistance = ent.Comp.MaxDistance;

        foreach (var result in rayCastResults)
        {
            if (!_physicQuery.TryComp(result.HitEntity, out var phys))
                continue;

            // WOLFGATE(Weapons): the rabbit was right, making the beams not hit and kill downed people
            if (!shooterInContainer && result.HitEntity != args.Target &&
                CompOrNull<RequireProjectileTargetComponent>(result.HitEntity)?.Active == true)
                continue;

            hitEntities.Add(result.HitEntity); // WOLFGATE(Weapons)
            hitDistances[result.HitEntity] = result.Distance; // WOLFGATE(ShipShields)
            latestDistance = result.Distance;

            hitCount++;

            if (hitCount > ent.Comp.MaxPierce)
                break;

            if ((phys.CollisionLayer & (int) ent.Comp.PierceCollisionMask) != 0x0)
                break;

            // WOLFGATE(ShipShields) START: log piercing targets after shield interception
            // _log.Add(LogType.HitScanHit,
            //     $"{ToPrettyString(shooter):user} hit {ToPrettyString(result.HitEntity):target}"
            //     + $" using {ToPrettyString(args.Gun):entity}.");
            // WOLFGATE END
        }

        var trace = new HitscanRaycastFiredEvent
        {
            FromCoordinates = args.FromCoordinates,
            ShotDirection = args.ShotDirection,
            Gun = args.Gun,
            Shooter = args.Shooter,
            HitEntities = hitEntities, // WOLFGATE(Weapons)
            DistanceTried = latestDistance,
            Predicted = args.Predicted, // WOLFGATE(Weapons)
            // WOLFGATE(Weapons): the client predicts the beam only; damage, stun and reflections stay server-side
            Canceled = _net.IsClient,
        };

        // WOLFGATE(ShipShields) START: stop piercing beams while retaining targets before the perimeter
        var shieldTrace = new WGShipShieldHitscanTraceEvent(ent.Owner, trace) { HitDistances = hitDistances };
        RaiseLocalEvent(ref shieldTrace);
        trace = shieldTrace.Trace;
        foreach (var hitEntity in trace.HitEntities)
        {
            _log.Add(LogType.HitScanHit,
                $"{ToPrettyString(shooter):user} hit {ToPrettyString(hitEntity):target}"
                + $" using {ToPrettyString(args.Gun):entity}.");
        }
        // WOLFGATE END
        RaiseLocalEvent(ent, ref trace);
    }
}
