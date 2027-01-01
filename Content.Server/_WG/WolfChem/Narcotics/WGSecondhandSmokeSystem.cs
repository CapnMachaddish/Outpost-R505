using Content.Server._WG.HeldBreath;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Chemistry.Containers.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Smoking;
using Robust.Shared.Map;

namespace Content.Server._WG.WolfChem.Narcotics;

/// <summary>
/// Second-hand smoke. Lit smokables and bong hits put smoke gas into the air and keep a share of what was smoked in a
/// reservoir at the source. Anyone breathing smoky air nearby draws from the reservoirs: how much by the smoke on their
/// tile, which builds up in closed rooms and thins out in big or scrubbed ones; what by the reservoirs' size and
/// distance.
/// </summary>
public sealed partial class WGSecondhandSmokeSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SolutionContainerSystem _solutions = default!;
    [Dependency] private WGHeldBreathSystem _heldBreath = default!;

    /// <summary>Share of everything smoked that stays in the air for others.</summary>
    public const float CarryFraction = 0.15f;

    /// <summary>Smoke gas released per unit smoked, in moles.</summary>
    public const float MolesPerUnit = 0.3f;

    /// <summary>Units inhaled per second for each mole of smoke on the breather's tile.</summary>
    public const float DosePerMole = 0.05f;

    /// <summary>Thinnest smoke on a tile that carries a dose, in moles.</summary>
    public const float MinMoles = 0.02f;

    /// <summary>How far a reservoir reaches, in tiles.</summary>
    public const float Range = 8f;

    /// <summary>Seconds for a reservoir to lose half of what it holds.</summary>
    public const float HalfLife = 90f;

    /// <summary>Seconds between updates. The share of the slowest burn, a cigarette's 0.02 a second, must come to at least 0.01.</summary>
    private const float Interval = 4f;

    private readonly Dictionary<EntityUid, Emission> _emissions = new();
    private readonly HashSet<Entity<RespiratorComponent>> _breathers = new();
    private readonly List<(Emission Emission, float Weight)> _sources = new();
    private readonly List<EntityUid> _spent = new();
    private float _accumulator;

    /// <summary>What one source has left in the air, and where it last smoked.</summary>
    private sealed class Emission
    {
        public EntityCoordinates Coordinates;
        public readonly Solution Reservoir = new();

        /// <summary>Decay owed but too small to take out yet.</summary>
        public float Owed;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < Interval)
            return;

        _accumulator -= Interval;
        BurnSmokables(Interval);
        if (_emissions.Count == 0)
            return;

        Decay(Interval);

        _breathers.Clear();
        foreach (var emission in _emissions.Values)
        {
            _lookup.GetEntitiesInRange(emission.Coordinates, Range, _breathers);
        }

        foreach (var breather in _breathers)
        {
            if (_atmos.GetContainingMixture(breather.Owner) is { } air)
                Breathe(breather, air.GetMoles(Gas.Smoke), Interval);
        }
    }

    /// <summary>Smokes a bong hit into the air at <paramref name="source"/>, taking its share out of
    /// <paramref name="smoked"/> before the smoker gets the rest.</summary>
    public void Exhale(EntityUid source, Solution smoked)
    {
        var burned = smoked.Volume;
        Release(source, burned, smoked.SplitSolution(burned * CarryFraction));
    }

    /// <summary>Doses one breather from the reservoirs in range, scaled by the smoke on their tile.</summary>
    public void Breathe(EntityUid uid, float smokeMoles, float seconds)
    {
        if (smokeMoles < MinMoles
            || _mobState.IsDead(uid)
            || _internals.AreInternalsWorking(uid)
            || _heldBreath.IsHolding(uid)
            || !HasComp<BloodstreamComponent>(uid))
            return;

        var coordinates = _transform.GetMoverCoordinates(uid);
        var total = 0f;
        _sources.Clear();
        foreach (var emission in _emissions.Values)
        {
            if (emission.Reservoir.Volume <= FixedPoint2.Zero
                || !coordinates.TryDistance(EntityManager, _transform, emission.Coordinates, out var distance)
                || distance > Range)
                continue;

            var weight = emission.Reservoir.Volume.Float() / (1f + distance);
            _sources.Add((emission, weight));
            total += weight;
        }

        if (total <= 0f)
            return;

        var dose = smokeMoles * DosePerMole * seconds;
        var inhaled = new Solution();
        foreach (var (emission, weight) in _sources)
        {
            var take = FixedPoint2.Min(emission.Reservoir.Volume, FixedPoint2.New(dose * weight / total));
            if (take > FixedPoint2.Zero)
                inhaled.AddSolution(emission.Reservoir.SplitSolution(take), null);
        }

        if (inhaled.Volume <= FixedPoint2.Zero)
            return;

        _reactive.DoEntityReaction(uid, inhaled, ReactionMethod.Ingestion);
        _bloodstream.TryAddToChemicals(uid, inhaled);
    }

    /// <summary>Units a source still has in the air.</summary>
    public FixedPoint2 Reservoir(EntityUid source)
    {
        return _emissions.TryGetValue(source, out var emission) ? emission.Reservoir.Volume : FixedPoint2.Zero;
    }

    /// <summary>Lit cigarettes, cigars and pipes give up their share on top of what the smoker inhales.</summary>
    private void BurnSmokables(float seconds)
    {
        var query = EntityQueryEnumerator<SmokableComponent>();
        while (query.MoveNext(out var uid, out var smokable))
        {
            if (smokable.State != SmokableState.Lit
                || !_solutions.TryGetSolution(uid, smokable.Solution, out var solution, out var contents)
                || contents.Volume <= FixedPoint2.Zero)
                continue;

            var burned = smokable.InhaleAmount * seconds;
            Release(uid, burned, _solutions.SplitSolution(solution.Value, burned * CarryFraction));
        }
    }

    private void Release(EntityUid source, FixedPoint2 burned, Solution carried)
    {
        if (_atmos.GetContainingMixture(source, excite: true) is { } air)
            air.AdjustMoles(Gas.Smoke, burned.Float() * MolesPerUnit);

        if (carried.Volume <= FixedPoint2.Zero)
            return;

        if (!_emissions.TryGetValue(source, out var emission))
        {
            emission = new Emission();
            _emissions[source] = emission;
        }

        emission.Coordinates = _transform.GetMoverCoordinates(source);
        emission.Reservoir.AddSolution(carried, null);
    }

    private void Decay(float seconds)
    {
        var lost = 1f - MathF.Pow(0.5f, seconds / HalfLife);
        _spent.Clear();
        foreach (var (source, emission) in _emissions)
        {
            emission.Owed += emission.Reservoir.Volume.Float() * lost;
            var amount = FixedPoint2.New(emission.Owed);
            if (amount > FixedPoint2.Zero)
            {
                emission.Reservoir.RemoveSolution(amount);
                emission.Owed -= amount.Float();
            }

            if (emission.Reservoir.Volume <= FixedPoint2.Zero || !emission.Coordinates.IsValid(EntityManager))
                _spent.Add(source);
        }

        foreach (var source in _spent)
        {
            _emissions.Remove(source);
        }
    }
}
