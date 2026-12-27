using System.Linq;
using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Server._Mono.GridClaimer;
using Content.Server._NF.CryoSleep;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Companies;
using Content.Server._WG.Contracts;
using Content.Server._WG.Drydock;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Performance;
using Content.Server._WG.Rests;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Salvage.Magnet;
using Content.Server.Shuttles.Systems;
using Content.Server.Spawners.Components;
using Content.Server.Station.Components;
using Content.Server.StationEvents.Components;
using Content.Server.Warps;
using Content.Server.Worldgen.Systems.Debris;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Cleanup;
using Content.Shared._WG.Companies;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared._WG.ShipRepair;
using Content.Shared._WG.TradeGoods;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared._WG.Waypoints;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Station.Components;
using Content.Shared.Tiles;
using Robust.Server.Physics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Cleanup;

/// <summary>
/// Takes away, for good, the wrecks and derelicts grid stasis has kept asleep for a long time and that are nobody's.
/// Grid cleanup leaves one alone for its worth, its power or a shown label, so they stay for the round.
/// </summary>
/// <remarks>
/// By default it only logs what it would delete (<see cref="WGCleanupCVars.HullSweepDryRun"/>).
/// Anything unclear keeps the hull: a player only has to have come within reach of it, towed it or docked to it once. What
/// is kept is counted by reason in the log.
/// </remarks>
public sealed partial class WGHullSweepSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DebrisFeaturePlacerSystem _debris = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGGridDeleteSystem _gridDelete = default!;
    [Dependency] private WGGridStasisSystem _stasis = default!;

    /// <summary>Metres from a player's body within which a grid counts as touched: a throw or a tool's reach, and a second's walk.</summary>
    public const float TouchRange = 8f;

    private static readonly TimeSpan TouchEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PassEvery = TimeSpan.FromSeconds(30);

    /// <summary>How long a hull that had to stay is left before it is judged again, unless someone was in range, and how often the reasons are logged.</summary>
    private static readonly TimeSpan JudgeAgainAfter = TimeSpan.FromMinutes(10);

    private readonly Queue<EntityUid> _candidates = new();

    /// <summary>Hulls that had to stay, and when each may be judged again.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _notBefore = new();
    private readonly List<EntityUid> _lapsed = new();

    /// <summary>Per reason: the hulls that stayed since the last report, and how much stasis has paused on them.</summary>
    private readonly Dictionary<string, (int Hulls, int Asleep)> _kept = new();
    private readonly List<EntityUid> _tree = new();
    private const string SomeoneInRange = "someone in range";
    private bool _saidOff;
    private List<Entity<MapGridComponent>> _near = new();
    private TimeSpan _nextTouch;
    private TimeSpan _nextPass;
    private float _wait;
    private float _range;

    /// <summary>Hulls taken away since the server started, for tests and tuning.</summary>
    public int Swept { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGCleanupCVars.HullSweepAfter, value => _wait = value, true);
        Subs.CVar(_cfg, WGCleanupCVars.HullSweepRange, value => _range = value, true);
        Subs.CVar(_cfg, WGCleanupCVars.HullSweepDryRun, OnDryRun, true);
        SubscribeLocalEvent<PostGridSplitEvent>(OnPostSplit);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        InitializeTouch();
    }

    /// <summary>Lists the hulls that are due on the next update; for tests and admins.</summary>
    public void SweepNow()
    {
        _nextPass = TimeSpan.Zero;
    }

    /// <summary>A piece of a hull somebody has been on, or owns, is as much theirs.</summary>
    private void OnPostSplit(ref PostGridSplitEvent args)
    {
        if (HasComp<WGHullTouchedComponent>(args.OldGrid)
            || HasComp<StationMemberComponent>(args.OldGrid)
            || IsOwned(args.OldGrid))
            MarkTouched(args.Grid);
    }

    /// <summary>Whether a ship is a player's or a company's, bought or lent.</summary>
    private bool IsOwned(EntityUid grid)
    {
        return HasComp<ShuttleDeedComponent>(grid)
               || HasComp<ShipOwnershipComponent>(grid)
               || HasComp<WGCompanyShipComponent>(grid)
               || HasComp<WGCompanyHangarShipComponent>(grid)
               || HasComp<WGContractLoanerComponent>(grid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Noted whether or not the sweep is on, so turning it on mid-round takes nothing somebody has been aboard.
        var now = _timing.CurTime;
        if (now >= _nextTouch)
        {
            _nextTouch = now + TouchEvery;
            NoteTouched();
        }

        // Said once, as with stasis off no hull is ever asleep and the log would just stay empty.
        if (!_saidOff)
        {
            _saidOff = true;
            if (_wait > 0f && !_stasis.Enabled)
                Log.Info($"The hull sweep and its dry run find nothing while grid stasis is off: they need {WGStasisCVars.Enabled.Name}, and {WGStasisCVars.NpcShips.Name} for NPC ships.");
        }

        // Off, it takes nothing, but still reports on encounter ships.
        if (!(_wait > 0f))
            _candidates.Clear();

        // One hull a tick: judging one walks everything on it.
        if (_candidates.TryDequeue(out var grid))
        {
            Judge(grid);
            return;
        }

        if (now < _nextPass)
            return;

        _nextPass = now + PassEvery;
        Report(now);
        if (!(_wait > 0f))
            return;

        foreach (var (uid, rec) in _stasis.Grids)
        {
            if (IsDue(rec, now) && !_notBefore.ContainsKey(uid))
                _candidates.Enqueue(uid);
        }
    }

    /// <summary>Marks every grid a player's body is on or within reach of, and every one that holds a body with a mind.</summary>
    private void NoteTouched()
    {
        var actors = EntityQueryEnumerator<ActorComponent>();
        while (actors.MoveNext(out var uid, out _))
        {
            Touch(uid);
        }

        var minds = AllEntityQuery<MindComponent>();
        while (minds.MoveNext(out _, out var mind))
        {
            // One with a session was done above.
            if (mind.OwnedEntity is { } owned && !HasComp<ActorComponent>(owned))
                Touch(owned);
        }
    }

    private void Touch(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (TryComp<GhostComponent>(uid, out var ghost))
        {
            NoteAdminGhost(uid, ghost);
            return;
        }

        // Someone in a vehicle's cabin is where the vehicle is.
        if (TryComp<VehicleInteriorOccupantComponent>(uid, out var occupant) && Exists(occupant.Vehicle))
            uid = occupant.Vehicle;

        var at = _transform.GetMapCoordinates(uid);
        if (at.MapId == MapId.Nullspace)
            return;

        _near.Clear();
        _map.FindGridsIntersecting(at.MapId, Box2.CenteredAround(at.Position, new Vector2(TouchRange * 2f)), ref _near, approx: true, includeMap: false);
        foreach (var grid in _near)
        {
            MarkTouched(grid);
        }
    }

    /// <summary>Whether a hull has slept long enough to be looked at.</summary>
    private bool IsDue(WGStasisGrid rec, TimeSpan now)
    {
        return rec.State == WGGridStasisState.Paused
               && rec.Policy is WGStasisPolicy.Ownerless or WGStasisPolicy.NpcShip
               && rec.IdleSince is { } since
               && (now - since).TotalMinutes >= _wait;
    }

    /// <summary>Takes a hull away, or counts why it stays.</summary>
    private void Judge(EntityUid grid)
    {
        // It may have woken since it was listed.
        if (TerminatingOrDeleted(grid) || !_stasis.Grids.TryGetValue(grid, out var rec) || !IsDue(rec, _timing.CurTime))
            return;

        if (KeepReason(grid, out var aboard) is { } reason)
        {
            _would.Remove(grid);
            var (hulls, asleep) = _kept.GetValueOrDefault(reason);
            _kept[reason] = (hulls + 1, asleep + rec.Paused.Count);

            // Whoever is about may be on their way to it, so it waits its whole time again, not just until the next look.
            _notBefore[grid] = _timing.CurTime + (reason == SomeoneInRange ? TimeSpan.FromMinutes(_wait) : JudgeAgainAfter);
            return;
        }

        if (_dryRun)
        {
            NoteDryRun(grid, aboard, rec);
            return;
        }

        Log.Info($"Deleting {Describe(grid, aboard, rec)}.");

        // Leaving the map resets every paused flag, so what stasis recorded no longer holds.
        _stasis.Forget(grid);
        if (!_gridDelete.TryQueueDel(grid))
            QueueDel(grid);

        Swept++;
    }

    /// <summary>Why a hull must stay, or null when it is nobody's; <paramref name="aboard"/> counts what is on it.</summary>
    private string? KeepReason(EntityUid grid, out int aboard)
    {
        aboard = 0;

        if (_stasis.PolicyOf(grid, Transform(grid)) is not (WGStasisPolicy.Ownerless or WGStasisPolicy.NpcShip))
            return "owned or a station";

        if (HasComp<WGHullTouchedComponent>(grid)
            || HasComp<WGShipVisitedComponent>(grid)
            || HasComp<WGHulkComponent>(grid)
            || HasComp<WGHullSectionComponent>(grid)
            || HasComp<WGPaidRebuildComponent>(grid)
            || HasComp<WGWaypointsComponent>(grid))
            return "a player has been there";

        if (IsOwned(grid)
            || HasComp<WGSalvagedShipComponent>(grid)
            || TryComp<ClaimableGridComponent>(grid, out var claimable) && claimable.Claimed)
            return "owned or a station";

        if (HasComp<BecomesStationComponent>(grid)
            || HasComp<ProtectedGridComponent>(grid)
            || HasComp<CleanupImmuneComponent>(grid)
            || HasComp<WGDerelictComponent>(grid)
            || HasComp<WGContractWreckComponent>(grid)
            || HasComp<WGBluespaceEventGridComponent>(grid)
            || HasComp<LinkedLifecycleGridParentComponent>(grid)
            || HasComp<LinkedLifecycleGridChildComponent>(grid)
            || HasComp<SalvageMagnetTargetComponent>(grid)
            || _stasis.IsPinned(grid)
            || IsRuleGrid(grid)
            || !IsEncounterOver(grid))
            return "part of an event, contract or encounter";

        // Its chunk deletes it on unloading, and lays out a whole new field if it finds none of its wrecks left.
        if (_debris.GetDebrisOwner(grid) != null)
            return "a world chunk's own";

        foreach (var dock in _docking.GetDocks(grid))
        {
            if (dock.Comp.Docked)
                return "docked";
        }

        if (IsSomeoneInRange(grid))
            return SomeoneInRange;

        _tree.Clear();
        _tree.Add(grid);
        for (var i = 0; i < _tree.Count; i++)
        {
            var children = Transform(_tree[i]).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (IsSomebodys(child))
                    return "something of a player's aboard";

                if (IsLivingCrew(child)
                    || HasComp<GhostRoleComponent>(child)
                    || HasComp<SpawnPointComponent>(child)
                    || HasComp<ContainerSpawnPointComponent>(child)
                    || HasComp<WarpPointComponent>(child))
                    return "crewed, marked or a place to spawn";

                _tree.Add(child);
            }
        }

        aboard = _tree.Count - 1;
        return null;
    }

    /// <summary>A body someone plays or played, a cryo pod, or a thing bought, traded, lent, deeded or stored.</summary>
    private bool IsSomebodys(EntityUid uid)
    {
        return HasComp<ActorComponent>(uid)
               || TryComp<MindContainerComponent>(uid, out var mind) && mind.HasMind
               || HasComp<BankAccountComponent>(uid)
               || HasComp<CryoSleepComponent>(uid)
               || HasComp<CryoSleepFallbackComponent>(uid)
               || HasComp<CryostorageComponent>(uid)
               || HasComp<ShuttleDeedComponent>(uid)
               || HasComp<VendingMachinePurchaseComponent>(uid)
               || HasComp<WGTradeOriginComponent>(uid)
               || HasComp<Content.Server._WG.Augments.WGAugmentPaidComponent>(uid)
               || HasComp<WGContractItemComponent>(uid)
               || HasComp<WGContractLoanComponent>(uid)
               || HasComp<SafetyDepositBoxComponent>(uid)
               || HasComp<VehicleEnterComponent>(uid);
    }

    /// <summary>One of an NPC crew that is still alive.</summary>
    private bool IsLivingCrew(EntityUid uid)
    {
        return HasComp<WGCrewComponent>(uid) && !(TryComp<MobStateComponent>(uid, out var mob) && mob.CurrentState == MobState.Dead);
    }

    /// <summary>Whether a game rule loaded this grid for itself.</summary>
    private bool IsRuleGrid(EntityUid grid)
    {
        var rules = AllEntityQuery<RuleGridsComponent>();
        while (rules.MoveNext(out _, out var rule))
        {
            foreach (var loaded in rule.MapGrids)
            {
                if (loaded == grid)
                    return true;
            }
        }

        return false;
    }

    /// <summary>Whether no encounter holds this hull any more. One an admin crewed belongs to no encounter and stays.</summary>
    private bool IsEncounterOver(EntityUid grid)
    {
        if (TryComp<WGEncounterGridComponent>(grid, out var marker))
            return TerminatingOrDeleted(marker.Encounter);

        return !HasComp<WGCrewShipProfileComponent>(grid);
    }

    /// <summary>Whether anyone, ghosts and cameras too, is within range of the hull on its map.</summary>
    private bool IsSomeoneInRange(EntityUid grid)
    {
        if (!float.IsFinite(_range) || _range <= 0f)
            return true;

        var map = Transform(grid).MapID;
        var bounds = _lookup.GetWorldAABB(grid).Enlarged(_range);
        return _stasis.Viewers.Any(viewer => viewer.MapId == map && bounds.Contains(viewer.Position));
    }
}
