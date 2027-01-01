using Content.Server.NPC.HTN;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>
/// The <c>MobEva</c> job: out of air a mob walks to the nearest tile it can breathe on, a mob sent for a spare tank
/// walks to one and swaps it in, and an idle mob in safe air with a run-down tank walks to an air supply
/// (<c>WGPlaceAirSupply</c>) and fills it from the supply's own air. It outranks every other job, as air comes first.
/// </summary>
public sealed partial class MobEvaSystem : IMobJob
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobJobSystem _jobs = default!;
    [Dependency] private MobPlacesSystem _places = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly IReadOnlyCollection<string> JobStages = MobJobSystem.StagesOf<MobEvaStage>();

    /// <summary>The place kind mobs fill their tanks at.</summary>
    public static readonly ProtoId<MobPlaceKindPrototype> AirSupply = "WGPlaceAirSupply";

    /// <summary>How close a mob walks to a spare tank or an air supply to use it.</summary>
    private const float UseRange = 1f;

    private readonly HashSet<Entity<GasTankComponent>> _looseTanks = new();

    string IMobJob.JobName => "MobEva";
    int IMobJob.Priority => 120;
    MobJobCategory IMobJob.Category => MobJobCategory.Emergency;
    IReadOnlyCollection<string> IMobJob.Stages => JobStages;
    string IMobJob.Stage(EntityUid mob) => Stage(mob).ToString();
    int IMobJob.Revision(EntityUid mob) => CompOrNull<MobEvaComponent>(mob)?.ErrandRevision ?? 0;

    bool IMobJob.Goal(EntityUid mob, out EntityCoordinates goal, out float? range)
    {
        range = null;
        if (!TryGetErrandGoal(mob, out goal))
            return false;

        // Safe air starts at the tile boundary. A tank can be reached from the next tile.
        range = Stage(mob) == MobEvaStage.SafeAir ? 0.4f : UseRange;
        return true;
    }

    void IMobJob.GoalUnreachable(EntityUid mob, MobJobFailure failure)
    {
        if (TryComp<MobEvaComponent>(mob, out var eva))
            GiveUp((mob, eva));
    }

    HTNOperatorStatus IMobJob.Act(EntityUid mob, string stage)
    {
        if (!TryComp<MobEvaComponent>(mob, out var eva) || eva.Errand.ToString() != stage
            || !ErrandGoal((mob, eva), out var goal))
            return HTNOperatorStatus.Failed;

        var ent = (mob, eva);
        if (eva.Errand == MobEvaStage.SafeAir && !_transform.InRange(Transform(mob).Coordinates, goal, 0.5f)
            || eva.Source is { } source && !Allowed(mob, source, eva.Errand))
            return HTNOperatorStatus.Failed;

        switch (stage)
        {
            case nameof(MobEvaStage.Spare):
                if (eva.Source is not { } tank || !SwapTo(ent, tank))
                    return HTNOperatorStatus.Failed;
                break;
            case nameof(MobEvaStage.Refill):
                if (eva.Source is not { } supply || !FillAt(ent, supply))
                    return HTNOperatorStatus.Failed;
                eva.NextRefillSearch = _timing.CurTime + eva.RefillSearchGap;
                break;
        }

        EndErrand(ent);
        return HTNOperatorStatus.Finished;
    }

    void IMobJob.GoalEnded(EntityUid mob, MobJobEnd end)
    {
        if (end == MobJobEnd.Failed && TryComp<MobEvaComponent>(mob, out var eva))
            GiveUp((mob, eva));
    }

    /// <summary>Ends a walk that found no way there; the next search waits its gap rather than picking the same spot at once.</summary>
    private void GiveUp(Entity<MobEvaComponent> ent)
    {
        var eva = ent.Comp;
        var now = _timing.CurTime;
        if (eva.Errand == MobEvaStage.Refill)
            eva.NextRefillSearch = now + eva.RefillSearchGap;
        else
            eva.NextSafetySearch = now + eva.SafetySearchGap;
        EndErrand(ent);
    }

    private void InitializeJob()
    {
        SubscribeLocalEvent<MobEvaComponent, Robust.Shared.Player.PlayerAttachedEvent>(
            (Entity<MobEvaComponent> ent, ref Robust.Shared.Player.PlayerAttachedEvent _) => EndErrand(ent));
        SubscribeLocalEvent<MobEvaComponent, MobStandDownEvent>(
            (Entity<MobEvaComponent> ent, ref MobStandDownEvent _) => EndErrand(ent));
        SubscribeLocalEvent<MobEvaComponent, MobTraitsRemovedEvent>(
            (Entity<MobEvaComponent> ent, ref MobTraitsRemovedEvent _) => EndErrand(ent));
        SubscribeLocalEvent<MobEvaComponent, ComponentShutdown>((uid, eva, _) => EndErrand((uid, eva)));
    }

    /// <summary>The walk for air the mob is on, or None.</summary>
    public MobEvaStage Stage(EntityUid mob)
    {
        return CompOrNull<MobEvaComponent>(mob)?.Errand ?? MobEvaStage.None;
    }

    /// <summary>Where the mob's walk for air goes. False with none under way, or one whose spot has gone. Read-only.</summary>
    public bool TryGetErrandGoal(EntityUid mob, out EntityCoordinates goal)
    {
        goal = default;
        return TryComp<MobEvaComponent>(mob, out var eva) && ErrandGoal((mob, eva), out goal);
    }

    private bool ErrandGoal(Entity<MobEvaComponent> ent, out EntityCoordinates goal)
    {
        var eva = ent.Comp;
        goal = default;
        if (eva.Errand == MobEvaStage.None || _timing.CurTime >= eva.ErrandUntil)
            return false;

        if (eva.Source is { } source)
        {
            // A tank someone picked up, or a supply taken away, is no longer there to walk to.
            if (TerminatingOrDeleted(source) || Transform(source).GridUid == null
                || eva.Errand == MobEvaStage.Spare && (_container.IsEntityInContainer(source)
                    || !_errands.Owns(ent, source, MobClaimPurpose.None, eva.ErrandRevision))
                || eva.Errand == MobEvaStage.Refill && !HasComp<GasCanisterComponent>(source))
                return false;

            goal = Transform(source).Coordinates;
            return true;
        }

        if (eva.Errand != MobEvaStage.SafeAir || !eva.Destination.IsValid(EntityManager) || TerminatingOrDeleted(eva.Destination.EntityId))
            return false;

        goal = eva.Destination;
        return true;
    }

    /// <summary>Ends a walk that ran out of time or whose spot has gone, from the air check.</summary>
    private void DropStaleErrand(Entity<MobEvaComponent> ent)
    {
        if (ent.Comp.Errand != MobEvaStage.None && !ErrandGoal(ent, out _))
            EndErrand(ent);
    }

    /// <summary>
    /// Sends the mob to the nearest loose tank it could swap its run-down one for, lying in air it can breathe on its
    /// grid. A walk to an air supply already under way stands. False when there is none.
    /// </summary>
    public bool SeekSpare(EntityUid mob)
    {
        if (!TryComp<MobEvaComponent>(mob, out var eva) || eva.Errand is MobEvaStage.Refill or MobEvaStage.Spare)
            return eva?.Errand == MobEvaStage.Spare;

        var now = _timing.CurTime;
        if (now < eva.NextSafetySearch || Grid(mob) is not { } grid)
            return false;

        eva.NextSafetySearch = now + eva.SafetySearchGap;
        var breath = Breath(mob);
        var here = _transform.GetWorldPosition(mob);
        var map = Transform(grid.Owner).MapUid;
        EntityUid? best = null;
        var distance = float.MaxValue;
        _looseTanks.Clear();
        _lookup.GetLocalEntitiesIntersecting(grid.Owner, grid.Comp.LocalAABB, _looseTanks, LookupFlags.Uncontained);
        foreach (var (tank, gas) in _looseTanks)
        {
            if (!IsSpareFor(mob, eva, tank, gas))
                continue;

            var xform = Transform(tank);
            var squared = (_transform.GetWorldPosition(xform) - here).LengthSquared();
            if (squared >= distance
                || !SafeTile(breath, grid, map, _maps.TileIndicesFor(grid.Owner, grid.Comp, xform.Coordinates), 0.1f))
                continue;

            best = tank;
            distance = squared;
        }

        if (best is not { } found || !_errands.TryClaim(mob, found, MobClaimPurpose.None,
                time: eva.ErrandTime, revision: eva.ErrandRevision + 1))
            return false;

        StartErrand((mob, eva), MobEvaStage.Spare, default, found);
        return true;
    }

    /// <summary>Starts a walk to the nearest tile the mob can breathe on, unless one is under way or it looked lately.</summary>
    private void SeekSafeAir(Entity<MobEvaComponent> ent, TransformComponent xform, TimeSpan now)
    {
        var eva = ent.Comp;
        if (eva.Errand == MobEvaStage.SafeAir || now < eva.NextSafetySearch || Grid(ent, xform) is not { } grid)
            return;

        eva.NextSafetySearch = now + eva.SafetySearchGap;
        var breath = Breath(ent);
        var origin = _maps.TileIndicesFor(grid.Owner, grid.Comp, xform.Coordinates);
        var gridMap = Transform(grid.Owner).MapUid;
        foreach (var tile in MobHazardSystem.TilesOutward(origin, eva.SafeAirRange))
        {
            if (!SafeTile(breath, grid, gridMap, tile, 0.1f))
                continue;

            if (eva.Errand == MobEvaStage.Spare && eva.Source is { } claimed)
                _errands.Release(ent, claimed, eva.ErrandRevision);

            StartErrand(ent, MobEvaStage.SafeAir, _maps.GridTileToLocal(grid.Owner, grid.Comp, tile), null);
            return;
        }
    }

    /// <summary>
    /// An idle mob in safe air whose tank has run down walks to an air supply of gas it can breathe and fills it there
    /// from the supply's own air. Nothing is made from nothing.
    /// </summary>
    private void UpdateRefill(Entity<MobEvaComponent> ent, TransformComponent xform, TimeSpan now)
    {
        var eva = ent.Comp;
        if (eva.Errand != MobEvaStage.None || now < eva.NextRefillSearch)
            return;

        eva.NextRefillSearch = now + eva.RefillSearchGap;
        if (BreathingTank(ent) is not { } tank || tank.Comp.Air.Pressure >= eva.RefillBelow
            || xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var gridComp)
            || _jobs.TryGetActiveJob(ent, out _, out _)
            || !_proto.TryIndex(AirSupply, out var kind))
            return;

        var attempt = new MobEvaRefillAttemptEvent();
        RaiseLocalEvent(ent, ref attempt);
        if (attempt.Cancelled)
            return;

        var breath = Breath(ent);
        var here = _transform.GetWorldPosition(xform);
        EntityUid? best = null;
        var distance = float.MaxValue;
        foreach (var candidate in _places.Places((gridUid, gridComp), kind))
        {
            if (TerminatingOrDeleted(candidate) || !TryComp<GasCanisterComponent>(candidate, out var canister))
                continue;

            var candidateXform = Transform(candidate);
            var squared = (_transform.GetWorldPosition(candidateXform) - here).LengthSquared();
            if (candidateXform.GridUid != gridUid || squared >= distance
                || !IsRefillSource(breath, canister.Air, eva.RefillPressure)
                || !BreathableAt(breath, gridUid, candidateXform.MapUid,
                    _maps.TileIndicesFor(gridUid, gridComp, candidateXform.Coordinates), eva.SupplyFoulAir)
                || !_errands.Free(ent, candidate)
                || !Allowed(ent, candidate, MobEvaStage.Refill))
                continue;

            best = candidate;
            distance = squared;
        }

        if (best is { } source)
            StartErrand(ent, MobEvaStage.Refill, default, source);
    }

    /// <summary>Whether the mob is walking for air: to safe air, a spare tank or an air supply.</summary>
    public bool OnErrand(EntityUid mob)
    {
        return Stage(mob) != MobEvaStage.None;
    }

    /// <summary>Whether the mob is walking to an air supply to fill its tank.</summary>
    public bool Refilling(EntityUid mob)
    {
        return Stage(mob) == MobEvaStage.Refill;
    }

    /// <summary>Ends the mob's walk for air, or only a walk of the given step.</summary>
    public void EndErrand(Entity<MobEvaComponent> ent, MobEvaStage? only = null)
    {
        var eva = ent.Comp;
        if (eva.Errand == MobEvaStage.None || only != null && eva.Errand != only)
            return;

        if (eva.Errand == MobEvaStage.Spare && eva.Source is { } tank)
            _errands.Release(ent, tank, eva.ErrandRevision);

        eva.ErrandRevision++;
        _jobs.Invalidate(ent);
        eva.Errand = MobEvaStage.None;
        eva.Source = null;
        eva.Destination = default;
    }

    private void StartErrand(Entity<MobEvaComponent> ent, MobEvaStage stage, EntityCoordinates destination, EntityUid? source)
    {
        var eva = ent.Comp;
        _jobs.Invalidate(ent);
        eva.Errand = stage;
        eva.Destination = destination;
        eva.Source = source;
        eva.ErrandUntil = _timing.CurTime + eva.ErrandTime;
        eva.ErrandRevision++;
    }

    /// <summary>Takes the spare tank off the floor into the suit's tank slot, putting the old one down, once in reach.</summary>
    private bool SwapTo(Entity<MobEvaComponent> ent, EntityUid spare)
    {
        var (mob, eva) = ent;
        if (TerminatingOrDeleted(spare) || _container.IsEntityInContainer(spare)
            || !TryComp<GasTankComponent>(spare, out var gas) || !IsUsableSpare(spare, gas, eva.ReservePressure, mob)
            || !_interaction.InRangeUnobstructed(mob, spare))
            return false;

        if (_inventory.TryGetSlotEntity(mob, eva.TankSlot, out var old))
        {
            if (TryComp<GasTankComponent>(old, out var oldGas) && oldGas.IsConnected)
                _tanks.DisconnectFromInternals((old.Value, oldGas), mob);
            if (!_inventory.TryUnequip(mob, eva.TankSlot, silent: true))
                return false;
        }

        if (_inventory.TryEquip(mob, spare, eva.TankSlot, silent: true))
            return true;
        if (old != null)
            _inventory.TryEquip(mob, old.Value, eva.TankSlot, silent: true);
        return false;
    }

    /// <summary>Fills the tank the mob breathes from at the air supply, once in reach and if its air is still breathable.</summary>
    private bool FillAt(Entity<MobEvaComponent> ent, EntityUid supply)
    {
        if (TerminatingOrDeleted(supply) || !TryComp<GasCanisterComponent>(supply, out var canister)
            || BreathingTank(ent) is not { } tank || !_interaction.InRangeUnobstructed(ent.Owner, supply))
            return false;

        // Its air may have changed since the walk began, a pipe net merged in: only breathable gas goes in the tank.
        if (!IsRefillSource(Breath(ent), canister.Air, ent.Comp.RefillPressure))
            return false;

        var air = tank.Comp.Air;
        var target = ent.Comp.RefillPressure;
        if (air.Volume <= 0f || canister.Air.Temperature <= 0f || air.Pressure >= target)
            return false;

        var moles = (target - air.Pressure) * air.Volume / (Atmospherics.R * canister.Air.Temperature);
        _atmos.Merge(air, canister.Air.Remove(moles));
        return true;
    }

    /// <summary>The tank a mob breathes from: the connected one, else the one internals would pick.</summary>
    private Entity<GasTankComponent>? BreathingTank(EntityUid mob)
    {
        if (TryComp<Content.Shared.Body.Components.InternalsComponent>(mob, out var internals)
            && internals.GasTankEntity is { } connected && TryComp<GasTankComponent>(connected, out var gas))
            return (connected, gas);

        if (!TryComp<InventoryComponent>(mob, out var inventory) || !TryComp<ContainerManagerComponent>(mob, out var containers))
            return null;

        return _internals.FindBestGasTank((mob, null, inventory, containers));
    }

    /// <summary>A supply worth filling from: breathable at regulator pressure, with plenty left to spare.</summary>
    private static bool IsRefillSource(MobBreath breath, GasMixture air, float refillPressure)
    {
        return air.Pressure > refillPressure * 1.5f && IsBreathable(breath, air, Atmospherics.OneAtmosphere);
    }

    /// <summary>Whether a mob could stand on the tile and breathe without a suit.</summary>
    private bool SafeTile(MobBreath breath, Entity<MapGridComponent> grid, EntityUid? map, Vector2i tile, float contaminants)
    {
        return _maps.TryGetTileRef(grid.Owner, grid.Comp, tile, out var turf) && !turf.Tile.IsEmpty
               && BreathableAt(breath, grid.Owner, map, tile, contaminants)
               && !_turf.IsTileBlocked(grid.Owner, tile, CollisionGroup.MobMask, grid.Comp);
    }

    /// <summary>The grid the mob looks for air on: the one it stands on, else its leash's home grid.</summary>
    private Entity<MapGridComponent>? Grid(EntityUid mob, TransformComponent? xform = null)
    {
        xform ??= Transform(mob);
        var grid = xform.GridUid ?? CompOrNull<MobLeashComponent>(mob)?.HomeGrid;
        return grid is { } uid && !TerminatingOrDeleted(uid) && TryComp<MapGridComponent>(uid, out var comp)
            && xform.MapUid is { } map && Transform(uid).MapUid == map
            ? new Entity<MapGridComponent>(uid, comp)
            : null;
    }

    private bool Allowed(EntityUid mob, EntityUid source, MobEvaStage stage)
    {
        var ev = new MobEvaSourceEvent(source, stage);
        RaiseLocalEvent(mob, ref ev);
        return !ev.Cancelled;
    }
}
