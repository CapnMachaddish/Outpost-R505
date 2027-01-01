using Content.Server.Construction;
using Content.Server.Construction.Completions;
using Content.Server.Destructible;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._WG.ShipCondition;
using Content.Shared._WG.Shuttles;
using Content.Shared.Damage;
using Content.Shared.Destructible;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShipCondition;

/// <summary>
/// Estimates how whole a ship is against its repair record. <see cref="Ask"/> answers with the last known value and
/// queues a new reading only if the ship changed; readings share a budget per tick.
/// </summary>
public sealed partial class WGShipConditionSystem : EntitySystem
{
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    /// <summary>Recorded tiles and parts looked at in a tick, over all ships. A tick may pass it by one 5x5 chunk.</summary>
    public const int ChecksPerTick = 2000;

    /// <summary>What a missing part costs of the budget, as its tile is searched for a replacement.</summary>
    private const int MissingCost = 10;

    /// <summary>Least time from the end of one reading of a ship to the next.</summary>
    public static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(5);

    /// <summary>Ships asked about since they were loaded.</summary>
    private readonly Dictionary<EntityUid, KnownShip> _ships = new();
    private readonly Queue<EntityUid> _queue = new();

    /// <summary>Parts taken out of a ship by hand, by the network ID its record knows them by.</summary>
    private readonly HashSet<NetEntity> _takenOut = new();

    /// <summary>How much of <see cref="ChecksPerTick"/> the last tick used.</summary>
    public int ChecksLastTick { get; private set; }

    /// <summary>What is known of one ship.</summary>
    private sealed class KnownShip
    {
        public WGShipCondition? Value;

        /// <summary>Whether a tile or part changed since the last reading began.</summary>
        public bool Changed = true;
        public bool Queued;

        /// <summary>When the repair record was last modified, as of the last reading.</summary>
        public GameTick Record;
        public TimeSpan NextRead;

        /// <summary>Hull tiles taken up by hand.</summary>
        public HashSet<Vector2i>? OpenedTiles;
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<ShipRepairableComponent, DamageChangedEvent>(OnDamageChanged);

        SubscribeLocalEvent<ShipRepairableComponent, ConstructionBeforeDeleteEvent>(OnConstructionDelete);
        SubscribeLocalEvent<ShipRepairableComponent, ConstructionChangeEntityEvent>(OnConstructionChange);
        SubscribeLocalEvent<ShipRepairableComponent, DestructionEventArgs>(OnDestroyed);
        SubscribeLocalEvent<ShipRepairableComponent, WGHullDeconstructedEvent>(OnRcdRemoved);
        SubscribeLocalEvent<ShipRepairDataComponent, WGHullTileDeconstructedEvent>(OnTileRemoved);

        SubscribeLocalEvent<WGShipPartAwayComponent, EntParentChangedMessage>(OnAwayMoved);
        SubscribeLocalEvent<WGShipPartAwayComponent, EntityTerminatingEvent>(OnAwayGone);

        SubscribeLocalEvent<GridRemovalEvent>(OnGridRemoved);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    /// <summary>
    /// The ship's last known condition, or null if it is unknown: the grid has no repair record, or was never read yet.
    /// Never scans. Asking queues a reading if something changed, so ask again for a fresher value; asking for many
    /// ships every few seconds is fine.
    /// </summary>
    public WGShipCondition? Ask(EntityUid ship)
    {
        if (TerminatingOrDeleted(ship) || !TryComp<ShipRepairDataComponent>(ship, out var data))
            return null;

        var known = Track(ship);
        if (!known.Queued
            && _timing.CurTime >= known.NextRead
            && (known.Changed || data.LastModifiedTick != known.Record))
        {
            known.Queued = true;
            _queue.Enqueue(ship);
        }

        return known.Value;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var budget = ChecksPerTick;
        while (budget > 0 && (_reading != null || BeginNext()))
        {
            budget -= ReadChunk();
        }

        ChecksLastTick = ChecksPerTick - budget;
    }

    private KnownShip Track(EntityUid ship)
    {
        if (!_ships.TryGetValue(ship, out var known))
            _ships[ship] = known = new KnownShip();

        return known;
    }

    /// <summary>Marks a ship somebody asked about for a new reading; any other grid costs one failed lookup.</summary>
    private void MarkChanged(EntityUid? grid)
    {
        if (grid is { } uid && _ships.TryGetValue(uid, out var known))
            known.Changed = true;
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        if (!_ships.TryGetValue(args.Entity.Owner, out var known))
            return;

        known.Changed = true;
        if (known.OpenedTiles is not { Count: > 0 } opened || !TryComp<ShipRepairDataComponent>(args.Entity.Owner, out var data))
            return;

        // A floor laid again is recorded hull once more, so losing it before the next reading is damage.
        foreach (var change in args.Changes)
        {
            if (opened.Contains(change.GridIndices)
                && StoredTile(data, change.GridIndices) is { } stored
                && IsDeck(change.NewTile.TypeId, stored))
                opened.Remove(change.GridIndices);
        }
    }

    /// <summary>Raised as a part is built, bolted down, unbolted, deleted or moved to another grid.</summary>
    private void OnAnchorChanged(ref AnchorStateChangedEvent args)
    {
        MarkChanged(args.Transform.GridUid);
    }

    /// <summary>A recorded part that isn't aboard went somewhere else, where it may count as lost or as carried off.</summary>
    private void OnAwayMoved(Entity<WGShipPartAwayComponent> ent, ref EntParentChangedMessage args)
    {
        MarkRecordedBy(ent);
    }

    private void OnAwayGone(Entity<WGShipPartAwayComponent> ent, ref EntityTerminatingEvent args)
    {
        MarkRecordedBy(ent);
    }

    /// <summary>Marks the ships a part is on record with. Each notes itself again if it still finds the part away.</summary>
    private void MarkRecordedBy(Entity<WGShipPartAwayComponent> part)
    {
        foreach (var ship in part.Comp.Ships)
        {
            MarkChanged(ship);
        }

        part.Comp.Ships.Clear();
    }

    private void OnDamageChanged(Entity<ShipRepairableComponent> ent, ref DamageChangedEvent args)
    {
        MarkChanged(Transform(ent).GridUid);
    }

    private void OnConstructionDelete(Entity<ShipRepairableComponent> ent, ref ConstructionBeforeDeleteEvent args)
    {
        if (!args.Cancelled && !BrokenByDamage(ent))
            TakeOut(ent);
    }

    private void OnConstructionChange(Entity<ShipRepairableComponent> ent, ref ConstructionChangeEntityEvent args)
    {
        // Raised on the replacement as well.
        if (args.Old == ent.Owner && !BrokenByDamage(ent))
            TakeOut(ent);
    }

    /// <summary>Some construction graphs take a part apart by destroying it.</summary>
    private void OnDestroyed(Entity<ShipRepairableComponent> ent, ref DestructionEventArgs args)
    {
        if (!BrokenByDamage(ent))
            TakeOut(ent);
    }

    private void OnRcdRemoved(Entity<ShipRepairableComponent> ent, ref WGHullDeconstructedEvent args)
    {
        TakeOut(ent);
    }

    private void OnTileRemoved(Entity<ShipRepairDataComponent> ent, ref WGHullTileDeconstructedEvent args)
    {
        (Track(ent).OpenedTiles ??= new HashSet<Vector2i>()).Add(args.Index);
    }

    /// <summary>Notes a part as removed by hand, if the grid it stands on has a repair record.</summary>
    private void TakeOut(EntityUid part)
    {
        if (Transform(part).GridUid is { } grid && HasComp<ShipRepairDataComponent>(grid))
            _takenOut.Add(GetNetEntity(part));
    }

    /// <summary>Whether a part being removed had taken the damage that breaks it, or any if no amount is set.</summary>
    private bool BrokenByDamage(EntityUid part)
    {
        if (!TryComp<DamageableComponent>(part, out var damage) || damage.TotalDamage <= FixedPoint2.Zero)
            return false;

        var destroyedAt = _destructible.DestroyedAt(part);
        return destroyedAt == FixedPoint2.MaxValue || damage.TotalDamage >= destroyedAt;
    }

    private void OnGridRemoved(GridRemovalEvent args)
    {
        _ships.Remove(args.EntityUid);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _groups.Clear();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _ships.Clear();
        _queue.Clear();
        _takenOut.Clear();
        _reading = null;
    }
}
