using System.Linq;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Shuttles.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Damage;
using Content.Server._WG.Contracts;
using Content.Server._WG.Shipyard;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Body.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._WG.VgContracts;
using Content.Shared.Mobs;
using Content.Shared.Station.Components;

namespace Content.Server._WG.VgContracts;

/// <summary>Automatic objectives and evidence of crew participation.</summary>
public sealed partial class WGVgContractSystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCrewSystem _npcCrew = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private StationSystem _station = default!;

    /// <summary>The trade station id Caelestinus Central's grids carry.</summary>
    public const string Central = "Frontier";

    /// <summary>How long a ship must lie undocked with no powered helm to count as a wreck.</summary>
    public static readonly TimeSpan WreckTime = TimeSpan.FromHours(2);

    private void InitializeObjectives()
    {
        SubscribeLocalEvent<WGVgContractQuarryComponent, MobStateChangedEvent>(OnQuarryState);
        SubscribeLocalEvent<WGVgContractQuarryComponent, BeingGibbedEvent>(OnQuarryGibbed);
        SubscribeLocalEvent<WGVgContractQuarryComponent, EntityTerminatingEvent>(OnQuarryTerminating);
        SubscribeLocalEvent<WGVgContractHullComponent, EntityTerminatingEvent>(OnHullTerminating);
        SubscribeLocalEvent<ShipSoldEvent>(OnShipSold);
        SubscribeLocalEvent<WGCrewHullHitEvent>(OnHullHit);
        SubscribeLocalEvent<DockEvent>(OnDock);
        SubscribeLocalEvent<WGVgExtractionComponent, EntParentChangedMessage>(OnExtractionMoved);
        SubscribeLocalEvent<WGVgExtractionComponent, MobStateChangedEvent>(OnExtractionState);
        SubscribeLocalEvent<WGVgContractQuarryComponent, DamageChangedEvent>(OnQuarryDamage,
            before: [typeof(MobThresholdSystem)]);
    }

    private void OnQuarryDamage(EntityUid uid, WGVgContractQuarryComponent component, DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.Origin is not { } source ||
            _holders.HolderOf(_npcCrew.Wielder(source)) is not { } attacker)
            return;

        foreach (var contract in _contracts.Values)
        {
            if (contract.Status != WGVgContractStatus.Active || contract.Kind != WGVgContractKind.Cull
                || !contract.Crew.Contains(attacker))
                continue;
            foreach (var target in contract.Targets)
            {
                if (target.Body == uid)
                    target.Participated = true;
            }
        }
    }

    private void OnHullHit(ref WGCrewHullHitEvent args)
    {
        if (!HasComp<WGVgContractHullComponent>(args.Grid) || args.Grid == args.AttackerGrid)
            return;

        var attacker = args.AttackerGrid;
        foreach (var contract in _contracts.Values)
        {
            if (contract.Status != WGVgContractStatus.Active || contract.Kind != WGVgContractKind.Hull
                || !contract.Crew.Any(m => Body(m) is { } member && Transform(member).GridUid == attacker))
                continue;
            foreach (var target in contract.Targets)
            {
                if (target.Ship == args.Grid)
                    target.Participated = true;
            }
        }
    }

    /// <summary>An outcome without evidence goes to the client for review and cannot create a debt.</summary>
    private void FinishObjective(WGVgContract contract, WGVgTarget target)
    {
        if (contract.Dropping || !CanWork(contract))
            return;

        if (contract.Kind == WGVgContractKind.Cull && target.Person is { } person && !Eligible(person)
            || target.Ship is { } ship && HasComp<Content.Shared._WG.Newbie.WGNewbieShipComponent>(ship))
        {
            TargetGone(contract, target);
            return;
        }

        if (target.Participated)
        {
            TargetDone(contract, target);
            return;
        }

        target.State = WGVgTargetState.Review;
        Notify(contract.Client, Loc.GetString("wg-vg-contracts-notify-review", ("id", contract.Id), ("name", target.Name)));
        PushAll();
    }

    /// <summary>Once a second: looks at every pending target of a signed contract and keeps the marks in step.</summary>
    private void CheckObjectives()
    {
        var now = _timing.CurTime;
        var quarry = new HashSet<EntityUid>();
        var hulls = new HashSet<EntityUid>();
        var rescues = new HashSet<EntityUid>();
        foreach (var contract in _contracts.Values.Where(c => c.Status == WGVgContractStatus.Open && c.Kind == WGVgContractKind.Hull).ToList())
        {
            StrikeLostShips(contract);
        }

        foreach (var contract in _contracts.Values.Where(c => c.Status == WGVgContractStatus.Active).ToList())
        {
            foreach (var target in contract.Targets.Where(t => t.State == WGVgTargetState.Pending).ToList())
            {
                switch (contract.Kind)
                {
                    case WGVgContractKind.Cull when target.Person is { } person:
                        // The body they were in at the signing, or the first they are seen in if they had none.
                        target.Body ??= Body(person);
                        if (target.Body is not { } body)
                            break;

                        if (TerminatingOrDeleted(body) || !Eligible(person))
                            TargetGone(contract, target);
                        else
                            quarry.Add(body);
                        break;
                    case WGVgContractKind.Extraction when target.Person is { } person:
                        if (Body(person) is { } rescued)
                        {
                            rescues.Add(rescued);
                            CheckExtraction(contract, target, rescued);
                        }
                        break;
                    case WGVgContractKind.Hull:
                        if (CheckHull(contract, target, now) && target.Ship is { } ship)
                            hulls.Add(ship);
                        break;
                }
            }
        }

        Mark<WGVgContractQuarryComponent>(quarry);
        Mark<WGVgContractHullComponent>(hulls);
        Mark<WGVgExtractionComponent>(rescues);
    }

    /// <summary>Puts a mark on each entity named and takes it off every other that carries one.</summary>
    private void Mark<T>(HashSet<EntityUid> named) where T : Component, new()
    {
        foreach (var uid in named)
        {
            if (!TerminatingOrDeleted(uid))
                EnsureComp<T>(uid);
        }

        var marked = EntityQueryEnumerator<T>();
        while (marked.MoveNext(out var uid, out _))
        {
            if (!named.Contains(uid))
                RemCompDeferred<T>(uid);
        }
    }

    /// <summary>
    /// A ship deleted while its contract waits for a signer is struck from the list, where both sides see it before
    /// any money moves. With no ship left the contract closes.
    /// </summary>
    private void StrikeLostShips(WGVgContract contract)
    {
        foreach (var target in contract.Targets)
        {
            if (target.State == WGVgTargetState.Pending && (target.Ship is not { } ship || TerminatingOrDeleted(ship)))
                TargetGone(contract, target);
        }

        CloseIfNoShipIsLeft(contract);
    }

    /// <summary>Closes an unsigned hull contract that has no ship left on its list.</summary>
    private void CloseIfNoShipIsLeft(WGVgContract contract)
    {
        if (!contract.Live || contract.Saving)
            return;

        if (contract.Targets.Any(t => t.State == WGVgTargetState.Pending))
        {
            // A new revision needs fresh signatures and a new quote for the remaining ships.
            if (contract.Targets.RemoveAll(t => t.State == WGVgTargetState.Gone) > 0)
            {
                contract.Quote = 0;
                PushAll();
            }
            return;
        }

        Close(contract, WGVgCloseReason.Gone);
        Notify(contract.Client, Loc.GetString("wg-vg-contracts-notify-targets-gone", ("id", contract.Id)));
        PushAll();
    }

    /// <summary>The body a signed cull is on has died. Evidence of participation determines whether the client must review it.</summary>
    private void OnQuarryState(Entity<WGVgContractQuarryComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            QuarryEnded(ent, dead: true);
    }

    /// <summary>A living body torn apart has died, though it never lay dead. A corpse torn apart died before.</summary>
    private void OnQuarryGibbed(Entity<WGVgContractQuarryComponent> ent, ref BeingGibbedEvent args)
    {
        if (!_mobState.IsDead(ent))
            QuarryEnded(ent, dead: true);
    }

    /// <summary>
    /// A body that is deleted without having died, as a long cryo sleep deletes one, has left the sector. Nobody
    /// killed it, so it leaves the list. One that goes with its whole map is left to the next look.
    /// </summary>
    private void OnQuarryTerminating(Entity<WGVgContractQuarryComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!LostWithItsMap(ent))
            QuarryEnded(ent, dead: false);
    }

    /// <summary>Settles every signed cull on a body: done if it died, off the list if it only left.</summary>
    private void QuarryEnded(EntityUid body, bool dead)
    {
        foreach (var contract in _contracts.Values.Where(c => c.Status == WGVgContractStatus.Active && c.Kind == WGVgContractKind.Cull).ToList())
        {
            foreach (var target in contract.Targets.Where(t => t.State == WGVgTargetState.Pending && t.Body == body).ToList())
            {
                if (dead)
                    FinishObjective(contract, target);
                else
                    TargetGone(contract, target);
            }
        }
    }

    /// <summary>
    /// Whether something is being deleted along with the map it is on. Nothing is settled then, so no money moves
    /// while a server shuts down. In play the next look finds it gone.
    /// </summary>
    private bool LostWithItsMap(EntityUid uid)
    {
        return Transform(uid).MapUid is not { } map || TerminatingOrDeleted(map);
    }

    private void OnExtractionMoved(Entity<WGVgExtractionComponent> ent, ref EntParentChangedMessage args)
    {
        CheckArrivals(ent.Owner);
    }

    private void OnExtractionState(Entity<WGVgExtractionComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            CheckArrivals(ent.Owner);
    }

    /// <summary>Capture the escort at arrival or revival before anyone can walk up afterwards.</summary>
    private void CheckArrivals(EntityUid body)
    {
        if (LostWithItsMap(body) || TerminatingOrDeleted(body))
            return;

        foreach (var contract in _contracts.Values.Where(c => c.Status == WGVgContractStatus.Active && c.Kind == WGVgContractKind.Extraction).ToList())
        {
            foreach (var target in contract.Targets)
            {
                if (target.State == WGVgTargetState.Pending && target.Person is { } person && Body(person) == body)
                    CheckExtraction(contract, target, body);
            }
        }
    }

    private void CheckExtraction(WGVgContract contract, WGVgTarget target, EntityUid body)
    {
        if (!OnCentral(body))
        {
            target.Away = true;
            return;
        }

        if (target.Away && !_mobState.IsDead(body))
        {
            target.Participated = contract.Crew.Any(member => Body(member) is { } escort && escort != body &&
                !_mobState.IsDead(escort) && _transform.InRange(Transform(escort).Coordinates, Transform(body).Coordinates, 6f));
            FinishObjective(contract, target);
        }
    }

    /// <summary>Whether something stands on one of Caelestinus Central's own grids. A ship docked there is not Central.</summary>
    public bool OnCentral(EntityUid uid)
    {
        if (Transform(uid).GridUid is not { } grid)
            return false;

        if (IsCentral(grid))
            return true;

        return _station.GetOwningStation(grid) is { } station && TryComp<StationDataComponent>(station, out var data)
            && data.Grids.Any(IsCentral);
    }

    private bool IsCentral(EntityUid grid)
    {
        return TryComp<WGTradeStationComponent>(grid, out var station) && station.Id == Central;
    }

    private void OnDock(DockEvent args)
    {
        if (!HasComp<WGVgContractHullComponent>(args.GridAUid) && !HasComp<WGVgContractHullComponent>(args.GridBUid))
            return;

        foreach (var contract in _contracts.Values)
        {
            if (contract.Status != WGVgContractStatus.Active || contract.Kind != WGVgContractKind.Hull)
                continue;

            foreach (var target in contract.Targets)
            {
                if (target.Ship == args.GridAUid || target.Ship == args.GridBUid)
                    target.DarkSince = null;
            }
        }
    }

    /// <summary>
    /// Follows one ship on a hull contract. Returns whether it still needs its mark. A ship is a wreck once it has
    /// lain undocked with no powered helm for <see cref="WreckTime"/>, having had a powered helm since the signing.
    /// Time in dock is not counted, and the clock starts over after it.
    /// </summary>
    private bool CheckHull(WGVgContract contract, WGVgTarget target, TimeSpan now)
    {
        if (target.Ship is not { } ship || TerminatingOrDeleted(ship))
        {
            FinishObjective(contract, target);
            return false;
        }

        if (HasComp<Content.Shared._WG.Newbie.WGNewbieShipComponent>(ship))
        {
            TargetGone(contract, target);
            return false;
        }

        if (!TryComp<ShipActivityComponent>(ship, out var activity)
            || activity.LastChecked < contract.SignedAt || activity.LastChecked == TimeSpan.Zero)
            return true;

        if (!activity.InactiveLastCheck)
        {
            target.SeenActive = true;
            target.DarkSince = null;
            return true;
        }

        if (_docking.GetDocks(ship).Any(dock => dock.Comp.Docked))
        {
            target.DarkSince = null;
            return true;
        }

        target.DarkSince ??= now;
        if (!target.SeenActive || now - target.DarkSince < WreckTime)
            return true;

        FinishObjective(contract, target);
        return false;
    }

    /// <summary>
    /// A listed ship is being deleted: shot apart, broken up, or cleared away. It is gone, and how is not asked. A
    /// sold ship left the list at its sale.
    /// </summary>
    private void OnHullTerminating(Entity<WGVgContractHullComponent> ent, ref EntityTerminatingEvent args)
    {
        if (LostWithItsMap(ent))
            return;

        foreach (var contract in _contracts.Values.Where(c => c.Status == WGVgContractStatus.Active && c.Kind == WGVgContractKind.Hull).ToList())
        {
            foreach (var target in contract.Targets.Where(t => t.State == WGVgTargetState.Pending && t.Ship == ent.Owner).ToList())
            {
                FinishObjective(contract, target);
            }
        }
    }

    /// <summary>
    /// A sold ship leaves every list at its sale, signed for or not, and is never paid for. The yard takes the hull
    /// apart over the ticks that follow, and that end is no loss in the sector.
    /// </summary>
    private void OnShipSold(ref ShipSoldEvent ev)
    {
        var ship = ev.Shuttle;
        foreach (var contract in _contracts.Values.Where(c => c.Live && c.Kind == WGVgContractKind.Hull).ToList())
        {
            foreach (var target in contract.Targets.Where(t => t.Ship == ship && t.State is WGVgTargetState.Pending or WGVgTargetState.Review).ToList())
            {
                TargetGone(contract, target);
            }

            if (contract.Status == WGVgContractStatus.Open)
                CloseIfNoShipIsLeft(contract);
        }
    }
}
