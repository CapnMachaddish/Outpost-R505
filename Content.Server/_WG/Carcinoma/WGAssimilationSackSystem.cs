using System.Numerics;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.EntityTable;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Carcinoma;

/// <summary>Births newborns from <see cref="WGAssimilationSackComponent"/> sacks while a living player is near.</summary>
public sealed partial class WGAssimilationSackSystem : EntitySystem
{
    [Dependency] private EntityTableSystem _tables = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAssimilationSackComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<WGAssimilationSackComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextBirth = _timing.CurTime + ent.Comp.Interval;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGAssimilationSackComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.NextBirth > now)
                continue;

            comp.NextBirth = now + comp.Interval;
            if (_random.Prob(comp.Chance))
                TryBirth((uid, comp));
        }
    }

    /// <summary>Births one batch, cut to the room left under the cap. False when the sack is full or nobody is near.</summary>
    public bool TryBirth(Entity<WGAssimilationSackComponent> ent)
    {
        var comp = ent.Comp;
        comp.Newborns.RemoveAll(mob => TerminatingOrDeleted(mob) || _mobState.IsDead(mob));
        var room = comp.MaxAlive - comp.Newborns.Count;
        if (room <= 0 || !PlayerNear(_transform.GetMapCoordinates(ent), comp.PlayerRange))
            return false;

        var coordinates = Transform(ent).Coordinates;
        var table = _proto.Index(comp.Table).Table;
        var count = Math.Min(room, _random.Next(comp.Count.X, comp.Count.Y + 1));
        for (var i = 0; i < count; i++)
        {
            foreach (var newborn in _tables.GetSpawns(table))
            {
                comp.Newborns.Add(SpawnAtPosition(newborn, coordinates));
            }
        }

        return true;
    }

    /// <summary>Whether a living player is in range; one in a vehicle's cabin is where the vehicle is.</summary>
    private bool PlayerNear(MapCoordinates point, float range)
    {
        var players = EntityQueryEnumerator<ActorComponent>();
        while (players.MoveNext(out var player, out _))
        {
            if (HasComp<GhostComponent>(player) || _mobState.IsDead(player))
                continue;

            var body = TryComp<VehicleInteriorOccupantComponent>(player, out var occupant) && Exists(occupant.Vehicle)
                ? occupant.Vehicle
                : player;
            var at = _transform.GetMapCoordinates(body);
            if (at.MapId == point.MapId && Vector2.DistanceSquared(at.Position, point.Position) <= range * range)
                return true;
        }

        return false;
    }
}
