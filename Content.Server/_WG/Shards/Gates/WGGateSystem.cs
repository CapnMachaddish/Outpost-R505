using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Shards.Load;
using Content.Shared._WG.Shards;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Whitelist;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Shards.Gates;

/// <summary>
/// Puts gates on the edges of zones and takes people through them. What is behind a gate is settled when the first person
/// comes near, by what they think of, and is built while they walk up to it.
/// </summary>
public sealed partial class WGGateSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGShardLoadSystem _load = default!;
    [Dependency] private WGShardSystem _shards = default!;

    /// <summary>How near somebody has to come for a gate to stir, and to go through it, in tiles.</summary>
    private const float Near = 14f;

    private const float Through = 0.8f;

    /// <summary>Tiles around a gate that are free of trees and water, and how far in from it people come out.</summary>
    private const int Clear = 2;

    private const int StepsIn = 2;

    /// <summary>How far to the side of that they may come out where something is in the way.</summary>
    private const int Aside = 6;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.2);
    private static readonly ProtoId<ContentTileDefinition> Ground = "FloorDirt";

    private readonly Dictionary<EntityUid, List<EntityUid>> _people = new();
    private TimeSpan _nextLook;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShardStateChangedEvent>(OnShard);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookEvery;
        foreach (var people in _people.Values)
        {
            people.Clear();
        }

        var players = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid is { } map && !HasComp<GhostComponent>(uid))
                _people.GetOrNew(map).Add(uid);
        }

        // Those who go through leave the list they are on, so that is done after.
        var going = new List<(Entity<WGGateComponent> Gate, EntityUid Who)>();
        var gates = EntityQueryEnumerator<WGGateComponent, TransformComponent>();
        while (gates.MoveNext(out var uid, out var gate, out var xform))
        {
            if (xform.MapUid is { } map)
                Look((uid, gate), map, _transform.GetWorldPosition(xform), going);
        }

        foreach (var (gate, who) in going)
        {
            if (!TerminatingOrDeleted(gate) && !TerminatingOrDeleted(who))
                Pass(gate, who);
        }

        foreach (var map in _people.Where(pair => pair.Value.Count == 0).Select(pair => pair.Key).ToList())
        {
            _people.Remove(map);
        }
    }

    private void Look(Entity<WGGateComponent> gate, EntityUid map, Vector2 at, List<(Entity<WGGateComponent>, EntityUid)> going)
    {
        var state = WGGateState.Dark;
        foreach (var who in _people.GetValueOrDefault(map) ?? new List<EntityUid>())
        {
            var far = (_transform.GetWorldPosition(who) - at).Length();
            if (far > Near)
                continue;

            var now = WGGateState.Away;
            if (TryLead(gate, who, out var to, out _, out var away))
            {
                _shards.Wake(to);
                now = _shards.IsOpen(to) ? WGGateState.Open : WGGateState.Stirring;
            }
            else if (!away)
                continue;

            state = (WGGateState) Math.Max((byte) state, (byte) now);
            if (far <= Through && now >= WGGateState.Open)
                going.Add((gate, who));
        }

        if (gate.Comp.State == state)
            return;

        gate.Comp.State = state;
        _appearance.SetData(gate, WGGateVisuals.State, state);
        _lights.SetEnabled(gate, state >= WGGateState.Open);
        if (!_lights.TryGetLight(gate, out var light))
            return;

        gate.Comp.Light ??= light.Color;
        _lights.SetColor(gate, state == WGGateState.Away ? gate.Comp.AwayLight : gate.Comp.Light.Value, light);
    }

    /// <summary>Where a gate leads somebody. False if nowhere, or off this server.</summary>
    private bool TryLead(Entity<WGGateComponent> gate, EntityUid who, [NotNullWhen(true)] out WGShard? to, out EntityCoordinates? where, out bool away)
    {
        away = false;
        to = null;
        where = null;
        // Out of a zone that is going away no gate leads, and nothing new is made behind one.
        if (Transform(gate).MapUid is not { } map || !_shards.TryGetShard(map, out var from) || from.Goal == WGShardGoal.Gone)
            return false;

        var ev = new WGGateLeadsEvent(who, from, gate.Comp.Marked) { Gate = gate, Index = gate.Comp.Index };
        RaiseLocalEvent(ref ev);
        if (ev.To != null)
        {
            to = ev.To;
            where = ev.Where;
            return true;
        }

        away = ev.Away;
        if (away || gate.Comp.Marked || !TryComp<WGGatesComponent>(map, out var gates))
            return false;

        if (gates.Behind.TryGetValue(gate.Comp.Index, out var known) && _shards.TryGetShard(known, out to) && to.Goal != WGShardGoal.Gone)
            return true;

        to = Settle(from, gate, gates, who);
        return to != null;
    }

    /// <summary>Decides for good what is behind a gate, by what the first person to come near it has in mind.</summary>
    private WGShard? Settle(WGShard from, Entity<WGGateComponent> gate, WGGatesComponent gates, EntityUid who)
    {
        if (_proto.Index(from.Kind).Gates is not { } layout)
            return null;

        var thought = ThoughtOf(who);
        var to = thought is { OfPeople: true } && layout.ToPeople ? WithPeople(from) : null;
        if (to == null)
        {
            var pull = MathF.Max(0, _cfg.GetCVar(WGShardCVars.ThoughtPull));
            var choices = _proto.Index(layout.Table).Choices
                .FindAll(choice => _load.MayMake(choice.Kind))
                .ConvertAll(choice => (choice.Kind, Weight: choice.Weight * (thought != null && choice.Thoughts.Contains(thought.ID) ? pull : 1)));
            if (Pick(choices) is not { } kind)
                return null;

            to = _shards.Create(kind, _random.Next(1, int.MaxValue));
        }

        gates.Behind[gate.Comp.Index] = to.Id;
        Log.Debug($"{ToPrettyString(who)} came near gate {gate.Comp.Index} of {from}, thinking of {thought?.ID ?? "nothing"}. It leads to {to}.");
        return to;
    }

    /// <summary>A zone that people are in and that takes strangers in, if there is one.</summary>
    private WGShard? WithPeople(WGShard from)
    {
        var open = _shards.Shards
            .Where(shard => shard != from && _shards.IsOpen(shard) && _proto.Index(shard.Kind).Meet && _shards.IsInhabited(shard.Map!.Value))
            .ToList();
        return open.Count == 0 ? null : _random.Pick(open);
    }

    private ProtoId<WGShardKindPrototype>? Pick(List<(ProtoId<WGShardKindPrototype> Kind, float Weight)> choices)
    {
        var left = _random.NextFloat() * choices.Sum(choice => choice.Weight);
        foreach (var (kind, weight) in choices)
        {
            left -= weight;
            if (weight > 0 && left <= 0)
                return kind;
        }

        return choices.Count > 0 ? choices[^1].Kind : (ProtoId<WGShardKindPrototype>?) null;
    }

    /// <summary>What somebody thinks of: what they hold, the active hand first.</summary>
    public WGThoughtPrototype? ThoughtOf(EntityUid who)
    {
        var held = _hands.EnumerateHeld(who).ToList();
        if (_hands.GetActiveItem(who) is { } active)
            held.Insert(0, active);

        foreach (var thing in held)
        {
            var thought = _proto.EnumeratePrototypes<WGThoughtPrototype>()
                .Where(thought => _whitelist.IsValid(thought.Held, thing))
                .OrderByDescending(thought => thought.Priority)
                .ThenBy(thought => thought.ID, StringComparer.Ordinal)
                .FirstOrDefault();
            if (thought != null)
                return thought;
        }

        return null;
    }

    private void Pass(Entity<WGGateComponent> gate, EntityUid who)
    {
        // Somebody who went through just now may have taken them along.
        if (Transform(who).MapUid != Transform(gate).MapUid || (_transform.GetWorldPosition(who) - _transform.GetWorldPosition(gate)).Length() > Through)
            return;

        if (!TryLead(gate, who, out var to, out var where, out var away))
        {
            if (!away || Transform(gate).MapUid is not { } here || !_shards.TryGetShard(here, out var from))
                return;

            var ev = new WGGateAwayEvent(who, gate, from, gate.Comp.Index);
            RaiseLocalEvent(ref ev);
            return;
        }

        if (!_shards.IsOpen(to))
            return;

        if (where != null)
        {
            _shards.Cross(who, to, where.Value);
            return;
        }

        // The way out is found before anybody moves, and the arch there only put up once somebody has come. Where the edge has
        // no room for one beside the gates, there is none.
        var map = to.Map!.Value;
        var half = CompOrNull<WGGatesComponent>(map)?.Half ?? _shards.HalfSize(to);
        var gates = GatesOn(map);
        var arch = WGGatePlanner.Beside(gate.Comp.Spot.Opposite(), gates, half);
        if (FreeTile(map, arch ?? gate.Comp.Spot.Opposite(), half, gates) is not { } tile)
        {
            Log.Debug($"{ToPrettyString(who)} can't go through {ToPrettyString(gate)}: there is nowhere to stand in {to}.");
            return;
        }

        if (_shards.Cross(who, to, new EntityCoordinates(map, tile + new Vector2(0.5f, 0.5f))) && arch is { } spot && _proto.Index(to.Kind).Gates is { } layout)
            PutUp(map, layout.Arrival, spot.Tile(half));
    }

    /// <summary>The tiles of a zone's gates that lead somewhere.</summary>
    private List<Vector2i> GatesOn(EntityUid map)
    {
        var tiles = new List<Vector2i>();
        var query = EntityQueryEnumerator<WGGateComponent, TransformComponent>();
        while (query.MoveNext(out _, out var xform))
        {
            if (xform.MapUid == map)
                tiles.Add(xform.LocalPosition.Floored());
        }

        return tiles;
    }

    /// <summary>
    /// The nearest tile inward of a gate that somebody can stand on, as far as the middle and a little to the sides, and not
    /// right by a gate that leads somewhere.
    /// </summary>
    private Vector2i? FreeTile(EntityUid map, WGGateSpot spot, int half, List<Vector2i> gates)
    {
        var inward = spot.Inward.ToIntVec();
        var across = new Vector2i(inward.Y, inward.X);
        for (var steps = StepsIn; steps < half; steps++)
        {
            for (var side = 0; side <= Aside; side++)
            {
                foreach (var tile in new[] { spot.Tile(half, steps) + across * side, spot.Tile(half, steps) - across * side })
                {
                    if (!gates.Exists(gate => (gate - tile).Length <= Clear) && !_turf.IsTileBlocked(map, tile, CollisionGroup.MobMask))
                        return tile;
                }
            }
        }

        return null;
    }

    private void OnShard(ref WGShardStateChangedEvent args)
    {
        if (args.Shard is { State: WGShardState.Awake, Map: { } map } shard
            && args.Old == WGShardState.Building
            && _proto.Index(shard.Kind).Gates is { } layout)
            PutUpAll(shard, map, layout);
    }

    /// <summary>Puts other gates on a zone the next time it wakes, with something new behind them. The old ones have to be gone.</summary>
    public void Renumber(EntityUid map, int number)
    {
        var gates = EnsureComp<WGGatesComponent>(map);
        gates.Number = number;
        gates.Behind.Clear();
    }

    private void PutUpAll(WGShard shard, EntityUid map, WGGateLayout layout)
    {
        var gates = EnsureComp<WGGatesComponent>(map);
        if (gates.Half == 0)
            gates.Half = _shards.HalfSize(shard);
        var half = gates.Half;
        var places = WGGatePlanner.Places(shard.Seed, gates.Number, layout.Count + (layout.Marked != null ? 1 : 0));

        // Only once, or what people build there would be gone after every load.
        var clear = gates.Cleared != gates.Number;
        gates.Cleared = gates.Number;
        for (var i = 0; i < places.Count; i++)
        {
            var marked = layout.Marked is { } && i == places.Count - 1;
            if (clear)
                ClearGround(map, places[i], half);

            if (PutUp(map, marked ? layout.Marked!.Value : layout.Gate, places[i].Tile(half)) is not { } uid || !TryComp<WGGateComponent>(uid, out var gate))
                continue;

            gate.Index = i;
            gate.Spot = places[i];
        }
    }

    private EntityUid? PutUp(EntityUid map, EntProtoId proto, Vector2i tile)
    {
        var at = new EntityCoordinates(map, tile + new Vector2(0.5f, 0.5f));
        foreach (var there in _maps.GetAnchoredEntities(map, Comp<MapGridComponent>(map), tile))
        {
            if (Prototype(there)?.ID == proto.Id)
                return null;
        }

        return SpawnAttachedTo(proto, at);
    }

    /// <summary>Takes trees, rocks and water away from a gate and from where one comes out of it.</summary>
    private void ClearGround(EntityUid map, WGGateSpot spot, int half)
    {
        var grid = Comp<MapGridComponent>(map);
        var ground = _tiles[Ground.Id].TileId;
        for (var steps = -Clear; steps <= Clear + StepsIn; steps++)
        {
            var middle = spot.Tile(half, steps);
            var across = spot.Inward.ToIntVec();
            for (var side = -Clear; side <= Clear; side++)
            {
                var tile = middle + new Vector2i(across.Y, across.X) * side;
                if (!_maps.TryGetTileRef(map, grid, tile, out var there) || there.Tile.IsEmpty)
                    continue;

                foreach (var thing in _maps.GetAnchoredEntities(map, grid, tile).ToList())
                {
                    Del(thing);
                }

                if (_turf.IsTileBlocked(map, tile, CollisionGroup.MobMask) || steps == 0 && side == 0)
                    _maps.SetTile(map, grid, tile, new Tile(ground));
            }
        }
    }
}