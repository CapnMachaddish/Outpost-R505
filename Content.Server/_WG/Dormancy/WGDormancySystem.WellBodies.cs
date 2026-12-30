using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared.Atmos;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.NPC;
using Content.Shared._WG.Warmth;
using Content.Shared._WG.Wolfmed.CCVar;
using Content.Shared._WG.Wolfmed.Consciousness;

namespace Content.Server._WG.Dormancy;

/// <summary>
/// Lets a well body off-planet skip its upkeep while no player is near: unhurt, awake, with nothing in its blood and in
/// good, unchanging air, so every turn it skips would have left it as it is.
/// </summary>
public sealed partial class WGDormancySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private RespiratorSystem _respirator = default!;
    [Dependency] private EntityQuery<ActiveNPCComponent> _activeNpcQuery = default!;
    [Dependency] private EntityQuery<BreathingImmunityComponent> _noBreathQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageQuery = default!;
    [Dependency] private EntityQuery<InternalsComponent> _internalsQuery = default!;
    [Dependency] private EntityQuery<RespiratorComponent> _respiratorQuery = default!;
    [Dependency] private EntityQuery<WGWarmthComponent> _warmthQuery = default!;
    [Dependency] private EntityQuery<WolfmedConsciousnessComponent> _consciousnessQuery = default!;

    /// <summary>How often a body's air, blood and warmth are read. What hurts it is read twice a second.</summary>
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan WellPruneEvery = TimeSpan.FromSeconds(60);

    /// <summary>The air a body rests in, in kPa and kelvin. Outside it a body may be slowly harmed.</summary>
    private const float LeastPressure = 80f;
    private const float MostPressure = 140f;
    private const float LeastTemperature = 283.15f;
    private const float MostTemperature = 308.15f;

    /// <summary>How far each gas, in moles, and the temperature, in kelvin, may move from where a rest began.</summary>
    private const float GasDrift = 2f;
    private const float TemperatureDrift = 3f;

    /// <summary>The share of its blood a body needs to rest; under it, blood is still coming back.</summary>
    private const float FullBlood = 0.99f;

    private readonly Dictionary<EntityUid, WellBody> _wellBodies = new();
    private TimeSpan _wellBodyRest;
    private TimeSpan _nextWellPrune;

    /// <summary>How long a body has been well, and the air it was well in.</summary>
    private sealed class WellBody
    {
        public TimeSpan Since;
        public TimeSpan NextLook;
        public TimeSpan Seen;
        public bool Passed;
        public Entity<SolutionComponent>? Chemicals;
        public float Temperature;
        public readonly float[] Air = new float[Atmospherics.TotalNumberOfGases];
    }

    private void InitializeWellBodies()
    {
        Subs.CVar(_cfg, WolfmedCVars.WellBodyRestSeconds,
            value => _wellBodyRest = TimeSpan.FromSeconds(MathF.Max(0f, value)), true);
    }

    /// <summary>Whether the body has been well for long enough to skip its upkeep.</summary>
    private bool WellBodyRests(EntityUid uid, TransformComponent xform, EntityUid map)
    {
        var now = _timing.CurTime;
        _wellBodies.TryGetValue(uid, out var body);
        if (!SeemsWell(uid, xform, map) || body?.Chemicals is { } chemicals && Volume(chemicals) > FixedPoint2.Zero)
        {
            if (body != null)
                body.Since = now;

            return false;
        }

        if (body == null)
            _wellBodies[uid] = body = new WellBody { Since = now };

        body.Seen = now;
        if (now >= body.NextLook)
        {
            body.NextLook = now + LookEvery;
            var passed = LooksWell(uid, xform, body);
            // The rest counts from the look that passed, not from the last failed one.
            if (passed && !body.Passed)
                body.Since = now;

            body.Passed = passed;
        }

        // A failed look stands until a later one passes, however short the rest.
        return body.Passed && now - body.Since >= _wellBodyRest;
    }

    /// <summary>The quick half: nobody near, no mind of an NPC at work, and nothing hurting, bleeding or choking it.</summary>
    private bool SeemsWell(EntityUid uid, TransformComponent xform, EntityUid map)
    {
        if (_activeNpcQuery.HasComp(uid)
            || !_damageQuery.TryComp(uid, out var damage) || damage.TotalDamage > FixedPoint2.Zero
            || !_respiratorQuery.TryComp(uid, out var lungs)
            || lungs.SuffocationCycles > 0 || lungs.Saturation < lungs.SuffocationThreshold
            || !_bloodQuery.TryComp(uid, out var blood) || blood.BleedAmount > 0f)
            return false;

        if (_consciousnessQuery.TryComp(uid, out var consciousness)
            && (consciousness.Watching || consciousness.State != WolfmedConsciousness.Up))
            return false;

        return _mobState.IsAlive(uid) && !_offPlanetActive.Contains((map, ChunkOf(_transform.GetWorldPosition(xform))));
    }

    /// <summary>The slow half: full of blood, dry, at ease, breathing the room, and the room's air as it was.</summary>
    private bool LooksWell(EntityUid uid, TransformComponent xform, WellBody body)
    {
        if (_internalsQuery.TryComp(uid, out var internals) && internals.GasTankEntity != null)
            return false;

        if (_warmthQuery.TryComp(uid, out var warmth) && (warmth.Strain != WGWarmthStrain.None || warmth.Wetness > 0f))
            return false;

        if (!_bloodQuery.TryComp(uid, out var blood))
            return false;

        // An injection goes into this without the bloodstream hearing of it, so it is looked up here and read every time.
        _solutions.TryGetSolution(uid, blood.ChemicalSolutionName, out body.Chemicals);
        if (Volume(body.Chemicals) > FixedPoint2.Zero
            || Volume(blood.BloodSolution) < blood.BloodMaxVolume * FullBlood
            || _life.GetBleedRate(uid) > 0f)
            return false;

        if (_atmos.GetContainingMixture((uid, xform)) is not { } air
            || air.Pressure is < LeastPressure or > MostPressure
            || air.Temperature is < LeastTemperature or > MostTemperature)
            return false;

        // A resting body takes no breath, so one breath of this air has to be good for it.
        return SameAir(air, body) && (_noBreathQuery.HasComp(uid) || _respirator.WgIsGoodBreath((uid, null), air));
    }

    /// <summary>Whether the air is as it was when the rest began. If not, the rest begins again from this air.</summary>
    private static bool SameAir(GasMixture air, WellBody body)
    {
        var same = MathF.Abs(air.Temperature - body.Temperature) <= TemperatureDrift;
        for (var i = 0; i < Atmospherics.TotalNumberOfGases && same; i++)
        {
            same = MathF.Abs(air.GetMoles(i) - body.Air[i]) <= GasDrift;
        }

        if (same)
            return true;

        body.Temperature = air.Temperature;
        for (var i = 0; i < Atmospherics.TotalNumberOfGases; i++)
        {
            body.Air[i] = air.GetMoles(i);
        }

        return false;
    }

    private static FixedPoint2 Volume(Entity<SolutionComponent>? solution)
    {
        return solution is { } held ? held.Comp.Solution.Volume : FixedPoint2.Zero;
    }

    /// <summary>Forgets bodies nothing asked about in a while, such as deleted ones.</summary>
    private void PruneWellBodies()
    {
        var now = _timing.CurTime;
        if (now < _nextWellPrune)
            return;

        _nextWellPrune = now + WellPruneEvery;
        foreach (var (uid, body) in _wellBodies)
        {
            if (now - body.Seen > WellPruneEvery)
                _wellBodies.Remove(uid);
        }
    }
}
