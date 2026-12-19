using System.Numerics;
using Content.Server._Funkystation.Atmos.Components;
using Content.Server._NF.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Power.Generation.Teg;
using Content.Shared._FarHorizons.Power.Generation.FissionGenerator;
using Content.Shared._NF.Atmos.Components;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Performance;

/// <summary>
/// Every few seconds, works out which grids have a player near, has atmos report its load on them and on the rest, and
/// has it run the rest slower.
/// </summary>
public sealed partial class WGAtmosGaugeSystem : EntitySystem
{
    /// <summary>Seconds between samples.</summary>
    private const float Interval = 5f;

    /// <summary>How close, in metres, a player has to be for a grid to count as attended.</summary>
    private const float AttendedRange = 64f;

    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;

    private readonly HashSet<EntityUid> _attended = new();
    private List<Entity<MapGridComponent>> _grids = new();
    private float _accumulator;

    public override void Update(float frameTime)
    {
        _accumulator += frameTime;
        if (_accumulator < Interval)
            return;

        _accumulator -= Interval;
        _attended.Clear();
        var actors = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (actors.MoveNext(out var uid, out var actor, out var xform))
        {
            if (_ghostQuery.HasComp(uid) || _mobState.IsDead(uid))
                continue;

            AddGridsNear(xform);
            foreach (var view in actor.PlayerSession.ViewSubscriptions)
            {
                if (TryComp(view, out TransformComponent? viewXform))
                    AddGridsNear(viewXform);
            }
        }

        _atmos.WGSampleLoad(_attended);

        // Machines that make power or goods keep full speed, so leaving them costs their owner nothing.
        AddGridsOf<GasDepositExtractorComponent>();
        AddGridsOf<GasSalePointComponent>();
        AddGridsOf<CrystallizerComponent>();
        AddGridsOf<TegGeneratorComponent>();
        AddGridsOf<NuclearReactorComponent>();
        AddGridsOf<TurbineComponent>();
        _atmos.WGSetFullSpeed(_attended);
    }

    /// <summary>Counts the grids within reach of a view as attended.</summary>
    private void AddGridsNear(TransformComponent xform)
    {
        if (xform.MapID == MapId.Nullspace)
            return;

        if (xform.GridUid is { } aboard)
            _attended.Add(aboard);

        var reach = new Vector2(AttendedRange, AttendedRange);
        var position = _transform.GetWorldPosition(xform);
        _grids.Clear();
        _map.FindGridsIntersecting(xform.MapID, new Box2(position - reach, position + reach), ref _grids);
        foreach (var grid in _grids)
        {
            _attended.Add(grid.Owner);
        }
    }

    private void AddGridsOf<T>() where T : IComponent
    {
        var query = EntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid is { } grid)
                _attended.Add(grid);
        }
    }
}
