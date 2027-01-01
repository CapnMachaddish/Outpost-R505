using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._Mono.Detection;
using Content.Shared._Mono.Ships;
using Content.Shared._WG.Performance; // WOLFGATE(Performance)
using Content.Shared.Power.EntitySystems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._Mono.Detection;

/// <summary>
///     Handles the logic for thermal signatures.
/// </summary>
public sealed partial class ThermalSignatureSystem : EntitySystem
{
    [Dependency] private SharedPowerReceiverSystem _power = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const float UpdateIntervalSeconds = 1f;

    private const float HeatChangeThreshold = 1.02f;

    // WOLFGATE(Performance) START: each signature has its own tick of the second, and is refreshed on every fourth turn
    // private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(UpdateIntervalSeconds);
    // private TimeSpan _nextUpdateTime = TimeSpan.Zero;
    // private List<Entity<ThermalSignatureComponent>> _gridQueue = new();
    private const int SliceCount = 4;
    private readonly WGTickBuckets _due = new();

    /// <summary>Heat found so far on each grid; it becomes the grid's total once every signature has had its turn.</summary>
    private readonly Dictionary<EntityUid, float> _totals = new();
    private uint _roundStart;
    // WOLFGATE END

    private EntityQuery<ThermalSignatureComponent> _sigQuery;
    private EntityQuery<GunComponent> _gunQuery;
    private EntityQuery<MapGridComponent> _mapGridQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GridInitializeEvent>(OnGridInitialized);

        // some of this could also be handled in shared but there's no point since PVS is a thing
        SubscribeLocalEvent<MachineThermalSignatureComponent, GetThermalSignatureEvent>(OnMachineGetSignature);
        SubscribeLocalEvent<PassiveThermalSignatureComponent, GetThermalSignatureEvent>(OnPassiveGetSignature);

        SubscribeLocalEvent<ThermalSignatureComponent, GunShotEvent>(OnGunShot);
        SubscribeLocalEvent<PowerSupplierComponent, GetThermalSignatureEvent>(OnPowerGetSignature);
        SubscribeLocalEvent<ThrusterComponent, GetThermalSignatureEvent>(OnThrusterGetSignature);
        SubscribeLocalEvent<FTLDriveComponent, GetThermalSignatureEvent>(OnFTLGetSignature);

        _sigQuery = GetEntityQuery<ThermalSignatureComponent>();
        _gunQuery = GetEntityQuery<GunComponent>();
        _mapGridQuery = GetEntityQuery<MapGridComponent>();
    }

    private void OnGridInitialized(GridInitializeEvent args)
    {
        EnsureComp<ThermalSignatureComponent>(args.EntityUid);
    }

    private void OnGunShot(Entity<ThermalSignatureComponent> ent, ref GunShotEvent args)
    {
        if (_gunQuery.TryComp(ent, out var gun))
            ent.Comp.StoredHeat += gun.ShootThermalSignature;
    }

    private void OnMachineGetSignature(Entity<MachineThermalSignatureComponent> ent, ref GetThermalSignatureEvent args)
    {
        if (_power.IsPowered(ent.Owner))
            args.Signature += ent.Comp.Signature;
    }

    private void OnPassiveGetSignature(Entity<PassiveThermalSignatureComponent> ent, ref GetThermalSignatureEvent args)
    {
        args.Signature += ent.Comp.Signature;
    }

    private void OnPowerGetSignature(Entity<PowerSupplierComponent> ent, ref GetThermalSignatureEvent args)
    {
        args.Signature += ent.Comp.CurrentSupply * ent.Comp.HeatSignatureRatio;
    }

    private void OnThrusterGetSignature(Entity<ThrusterComponent> ent, ref GetThermalSignatureEvent args)
    {
        if (ent.Comp.Firing)
            args.Signature += ent.Comp.Thrust * ent.Comp.HeatSignatureRatio;
    }

    private void OnFTLGetSignature(Entity<FTLDriveComponent> ent, ref GetThermalSignatureEvent args)
    {
        var xform = Transform(ent);
        if (!TryComp<FTLComponent>(xform.GridUid, out var ftl))
            return;

        if (ftl.State == FTLState.Starting || ftl.State == FTLState.Cooldown)
            args.Signature += ent.Comp.ThermalSignature;
    }

    public override void Update(float frameTime)
    {
        // WOLFGATE(Performance) START: the signatures are spread over the second instead of one pass over all of them
        var tick = _timing.CurTick;
        var period = WGTickSpread.Period(_timing, UpdateIntervalSeconds);
        if (_due.Begin(tick, period))
        {
            // A round that started part way through the second missed some signatures, so its totals are dropped.
            if (tick.Value - _roundStart == (uint) period)
                PublishTotals();

            _roundStart = tick.Value;
            _totals.Clear();
            var query = EntityQueryEnumerator<ThermalSignatureComponent>();
            while (query.MoveNext(out var filed, out _))
            {
                _due.Add(filed);
            }
        }

        var sliceSeconds = UpdateIntervalSeconds * SliceCount;
        foreach (var uid in _due.Due)
        {
            if (!_sigQuery.TryComp(uid, out var sigComp))
                continue;

            // On its other turns a signature keeps its stored heat and only adds to the totals. Most are cold and add nothing.
            var refresh = WGTickSpread.Due(uid, tick, period * SliceCount);
            if (!refresh && sigComp.StoredHeat == 0f && sigComp.TotalHeat == 0f)
                continue;

            if (TerminatingOrDeleted(uid) || Paused(uid))
                continue;

            if (refresh)
            {
                var ev = new GetThermalSignatureEvent();
                RaiseLocalEvent(uid, ref ev);

                sigComp.StoredHeat += ev.Signature * sliceSeconds;
                sigComp.StoredHeat *= MathF.Pow(sigComp.HeatDissipation, sliceSeconds);
                // The last trace of an old fire counts as cold.
                if (!float.IsFinite(sigComp.StoredHeat) || MathF.Abs(sigComp.StoredHeat) < 0.01f) // WOLFGATE: one bad source must not poison a grid's heat for good
                    sigComp.StoredHeat = 0f;
            }

            if (_mapGridQuery.HasComp(uid))
            {
                _totals[uid] = _totals.GetValueOrDefault(uid) + sigComp.StoredHeat;
                continue;
            }

            sigComp.TotalHeat = sigComp.StoredHeat;
            if (Transform(uid).GridUid is { } gridUid)
                _totals[gridUid] = _totals.GetValueOrDefault(gridUid) + sigComp.StoredHeat;
        }
    }

    /// <summary>Gives every grid the heat the last round of turns found on it.</summary>
    private void PublishTotals()
    {
        var grids = EntityQueryEnumerator<MapGridComponent, ThermalSignatureComponent>();
        while (grids.MoveNext(out var gridUid, out _, out var gridSig))
        {
            var ent = new Entity<ThermalSignatureComponent>(gridUid, gridSig);
            ent.Comp.TotalHeat = _totals.GetValueOrDefault(gridUid);
            // WOLFGATE END

            // don't sync it if it didn't change heat much since last time, we don't need to sync 500 cold asteroids every system update
            if (ent.Comp.TotalHeat <= ent.Comp.LastUpdateHeat * HeatChangeThreshold
                && ent.Comp.TotalHeat >= ent.Comp.LastUpdateHeat / HeatChangeThreshold)
                continue;

            ent.Comp.LastUpdateHeat = ent.Comp.TotalHeat;
            Dirty(ent);
        }
    }
}
