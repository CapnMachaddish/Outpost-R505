using Content.Server._ES.TileFires;
using Content.Server._WG.ShipShields;
using Content.Shared._Mono.ArmorPiercing;
using Content.Shared._WG.ShipModules;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipModules;

/// <summary>Runs burn the hull: turns the heat a full ship can't hold into melted walls and fires aboard.</summary>
public sealed partial class WGBurnTheHullSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private ESTileFireSystem _fires = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;

    private static readonly TimeSpan BurnInterval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan SurveyInterval = TimeSpan.FromSeconds(10);
    private static readonly ProtoId<DamageTypePrototype> Heat = "Heat";

    /// <summary>Tiles tried for a wall or an open floor before a burn gives up.</summary>
    private const int Tries = 8;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipModuleActivatedEvent>(OnActivated);
        SubscribeLocalEvent<WGShipModuleDeactivatedEvent>(OnDeactivated);
        SubscribeLocalEvent<WGShipHeatFullEvent>(OnHeatFull);
    }

    private void OnActivated(ref WGShipModuleActivatedEvent args)
    {
        if (args.Module.Effect is WGBurnTheHullEffect effect)
            EnsureComp<WGBurnTheHullComponent>(args.Grid).Effect = effect;
    }

    private void OnDeactivated(ref WGShipModuleDeactivatedEvent args)
    {
        if (args.Module.Effect is WGBurnTheHullEffect)
            RemComp<WGBurnTheHullComponent>(args.Grid);
    }

    /// <summary>Saves up the heat the ship couldn't hold; it burns on the next pass, outside the heat code.</summary>
    private void OnHeatFull(ref WGShipHeatFullEvent args)
    {
        if (TryComp<WGBurnTheHullComponent>(args.Grid, out var burning) && float.IsFinite(args.Excess))
            burning.Excess += args.Excess;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGBurnTheHullComponent, MapGridComponent>();
        while (query.MoveNext(out var grid, out var burning, out var hull))
        {
            var effect = burning.Effect;
            var perBurn = MathF.Max(effect.HeatPerBurn, 1f);
            if (now < burning.NextBurn || burning.Excess < perBurn)
                continue;

            burning.NextBurn = now + BurnInterval;
            if (now >= burning.NextSurvey)
            {
                burning.NextSurvey = now + SurveyInterval;
                Survey(grid, hull, burning);
            }

            var burns = Math.Clamp((int) (burning.Excess / perBurn), 1, Math.Max(effect.MaxBurns, 1));
            // Past the most burns in a pass each one is hotter, so no heat goes missing.
            var damage = effect.WallDamage * MathF.Max(1f, burning.Excess / (burns * perBurn));
            burning.Excess = 0f;
            for (var i = 0; i < burns; i++)
            {
                BurnWall(grid, hull, burning, damage);
                if (_random.Prob(Math.Clamp(effect.FireChance, 0f, 1f)))
                    StartFire(grid, hull, burning);
            }
        }
    }

    /// <summary>Lists the hull's tiles, and those with a wall on them.</summary>
    private void Survey(EntityUid grid, MapGridComponent hull, WGBurnTheHullComponent burning)
    {
        burning.Tiles.Clear();
        burning.Walls.Clear();
        var tiles = _map.GetAllTiles(grid, hull);
        while (tiles.MoveNext(out var tile))
        {
            var indices = tile.Value.GridIndices;
            burning.Tiles.Add(indices);
            if (FindWall(grid, hull, indices) != null)
                burning.Walls.Add(indices);
        }
    }

    private EntityUid? FindWall(EntityUid grid, MapGridComponent hull, Vector2i tile)
    {
        foreach (var uid in _map.GetAnchoredEntities(grid, hull, tile))
        {
            if (HasComp<ArmorThicknessComponent>(uid) && !TerminatingOrDeleted(uid))
                return uid;
        }

        return null;
    }

    private void BurnWall(EntityUid grid, MapGridComponent hull, WGBurnTheHullComponent burning, float damage)
    {
        for (var i = 0; i < Tries && burning.Walls.Count > 0; i++)
        {
            var index = _random.Next(burning.Walls.Count);
            if (FindWall(grid, hull, burning.Walls[index]) is not { } wall)
            {
                burning.Walls.RemoveAt(index);
                continue;
            }

            _audio.PlayPvs(burning.Effect.BurnSound, wall);
            _damage.TryChangeDamage(wall, new DamageSpecifier(_prototype.Index(Heat), damage), true);
            return;
        }
    }

    private void StartFire(EntityUid grid, MapGridComponent hull, WGBurnTheHullComponent burning)
    {
        for (var i = 0; i < Tries && burning.Tiles.Count > 0; i++)
        {
            if (_fires.TryDoTileFire(_map.GridTileToLocal(grid, hull, _random.Pick(burning.Tiles))))
                return;
        }
    }
}

/// <summary>Burn the hull running on a ship's grid.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGBurnTheHullComponent : Component
{
    [ViewVariables]
    public WGBurnTheHullEffect Effect = new();

    /// <summary>Heat the ship couldn't hold and has yet to burn off.</summary>
    [ViewVariables]
    public float Excess;

    [ViewVariables]
    public TimeSpan NextBurn;

    [ViewVariables]
    public TimeSpan NextSurvey;

    /// <summary>Every tile of the hull at the last survey.</summary>
    public readonly List<Vector2i> Tiles = new();

    /// <summary>Tiles with a wall at the last survey.</summary>
    public readonly List<Vector2i> Walls = new();
}
