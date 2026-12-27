using System.Linq;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.NPC.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Body.Components;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.GameTicking;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Has a mob fetch the pressure gear on its home grid, wear it, switch its magboots and jetpack and put the gear back
/// after. Its internals are <see cref="MobEvaSystem"/>'s. A ship's crewman uses the lockers of its ship.
/// </summary>
public sealed partial class MobEvaGearSystem : EntitySystem
{
    private const int SearchDepth = 2;

    /// <summary>Ticks between two walks over the mobs for due gear checks.</summary>
    private const int WalkTicks = 2;

    /// <summary>A mob asleep or dead has its magboots and jetpack checked this many times less often.</summary>
    private const int AsleepSlowdown = 4;

    [Dependency] private EntityStorageSystem _entityStorage = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private MobInventorySystem _mobInventory = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private MobEvaSystem _eva = default!;
    [Dependency] private MobItemUseSystem _items = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobSupplySystem _supply = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedJetpackSystem _jetpack = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCrewEvaSystem _crewEva = default!;
    [Dependency] private WGCrewSystem _crew = default!;

    private readonly Dictionary<EntityUid, (TimeSpan Until, List<EntityUid> Items)> _gear = new();
    private readonly Dictionary<EntityUid, (EntityUid Mob, TimeSpan Until)> _claims = new();
    // The items in _claims by the mob that claimed them.
    private readonly Dictionary<EntityUid, HashSet<EntityUid>> _claimsBy = new();
    private readonly HashSet<EntityUid> _bare = new();
    private readonly Dictionary<EntityUid, EntityUid> _homes = new();
    private readonly List<(EntityUid Item, string Slot)> _worn = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<MobEvaGearComponent, MobEvaCheckEvent>(OnAirCheck);
        SubscribeLocalEvent<ActiveNPCComponent, ComponentInit>(OnWake);
    }

    /// <summary>A mob that wakes has its magboots and jetpack checked on the next walk, not when its asleep check was due.</summary>
    private void OnWake(Entity<ActiveNPCComponent> ent, ref ComponentInit args)
    {
        if (TryComp<MobEvaGearComponent>(ent, out var gear))
            gear.NextToggle = TimeSpan.Zero;
    }

    /// <summary>Switches the mob's jetpack off. A dead mob loses its traits, so this runs as the trait goes.</summary>
    public void StopJetpack(Entity<MobEvaGearComponent> ent)
    {
        if (!TerminatingOrDeleted(ent)
            && Find(ent, ent.Comp, MobEvaPiece.Jetpack) is { } pack
            && TryComp<JetpackComponent>(pack, out var jetpack))
            _jetpack.SetEnabled(pack, jetpack, false, ent);
    }

    /// <summary>Whether the mob wears a jetpack, switched on or not, so it can cross open space.</summary>
    public bool HasJetpack(Entity<MobEvaGearComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false) && Find(ent, ent.Comp, MobEvaPiece.Jetpack) != null;
    }

    /// <summary>Puts the suit's helmet up in air the mob cannot breathe, before its internals are seen to.</summary>
    private void OnAirCheck(Entity<MobEvaGearComponent> ent, ref MobEvaCheckEvent args)
    {
        if (!args.Breathable)
            _crewEva.FitSuitHelmet(ent);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _gear.Clear();
        _claims.Clear();
        _claimsBy.Clear();
        _bare.Clear();
        _homes.Clear();
    }

    /// <summary>Whether the mob has a reason to be in pressure gear now.</summary>
    public bool ShouldDress(Entity<MobEvaGearComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false)
            || _eva.IsImmune(ent)
            || HomeGrid(ent) is not { } grid
            || !TryComp<MapGridComponent>(grid, out var hull))
            return false;

        var comp = ent.Comp;
        if (!WantedAlone((ent, comp)))
            return false;

        comp.LastWanted = _timing.CurTime;
        return true;
    }

    /// <summary>
    /// The grid whose gear the mob uses: a crewman's ship, else the grid of its leash home, else where it stands.
    /// </summary>
    private EntityUid? HomeGrid(EntityUid mob)
    {
        var home = TryComp<WGCrewComponent>(mob, out var crew)
            ? _crew.HomeGrid(mob, crew)
            : CompOrNull<MobLeashComponent>(mob)?.HomeGrid;

        // A post or leash can outlive its ship; the mob then uses the gear where it stands.
        return home is { } grid && !TerminatingOrDeleted(grid) ? grid : Transform(mob).GridUid;
    }

    /// <summary>Whether the mob has a reason to be in pressure gear: bad air, or a hostile it cannot walk to.</summary>
    private bool WantedAlone(Entity<MobEvaGearComponent> ent)
    {
        // A mob that neither breathes nor feels pressure has no use for the gear.
        if (!HasComp<RespiratorComponent>(ent) && !HasComp<BarotraumaComponent>(ent))
            return false;

        var comp = ent.Comp;
        var xform = Transform(ent);
        if (comp.DressOnBadAir)
        {
            if (_timing.CurTime < comp.AheadUntil
                || !BreathableAt(ent, xform.Coordinates, comp.Contaminants)
                || TryComp<NPCSteeringComponent>(ent, out var steering)
                && steering.CurrentPath.TryPeek(out var next)
                && !BreathableAt(ent, next.Coordinates, comp.Contaminants))
                return true;
        }

        if (comp.DressOnBadHome
            && TryComp<MobLeashComponent>(ent, out var leash)
            && leash.Home.IsValid(EntityManager)
            && _transform.GetGrid(leash.Home) != null
            && !BreathableAt(ent, leash.Home, comp.Contaminants))
            return true;

        return comp.DressOnHostileAway && HostileAway(ent, xform);
    }

    /// <summary>
    /// Whether the point lies on a grid tile with air the mob can breathe. A point off any grid has none.
    /// </summary>
    private bool BreathableAt(EntityUid mob, EntityCoordinates coordinates, float contaminants)
    {
        return _transform.GetGrid(coordinates) is { } grid
            && TryComp<MapGridComponent>(grid, out var comp)
            && _eva.BreathableAt(mob, grid, _map.CoordinatesToTile(grid, comp, coordinates), contaminants);
    }

    /// <summary>
    /// Whether the mob's hostile is off any grid, or on a grid the mob cannot walk to, and near enough to go after.
    /// </summary>
    private bool HostileAway(Entity<MobEvaGearComponent> ent, TransformComponent xform)
    {
        if (!TryComp<MobSensesComponent>(ent, out var senses) || senses.Hostile is not { } hostile || !Exists(hostile))
            return false;

        var position = _transform.GetMapCoordinates(hostile);
        if (ent.Comp.AwayRange > 0f)
        {
            var own = _transform.GetMapCoordinates(ent.Owner, xform);
            if (position.MapId != own.MapId || (position.Position - own.Position).Length() > ent.Comp.AwayRange)
                return false;
        }

        var grid = Transform(hostile).GridUid;
        return grid == null || grid != xform.GridUid && !_ai.CanWalkTo(ent, position);
    }

    /// <summary>
    /// Whether the mob wears a pressure suit and helmet and breathes from a tank, or carries one it will breathe
    /// from as soon as the air turns bad, so bad air cannot hurt it.
    /// </summary>
    public bool IsSealed(Entity<MobEvaGearComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false)
            || !Worn(ent, ent.Comp, MobEvaPiece.Suit)
            || !Worn(ent, ent.Comp, MobEvaPiece.Helmet)
            || !TryComp<InternalsComponent>(ent, out var internals))
            return false;

        if (internals.GasTankEntity is { } tank && TryComp<GasTankComponent>(tank, out var gas))
            return gas.Air.Pressure > 0f;

        if (internals.BreathTools.Count == 0)
            return false;

        foreach (var item in _inventory.GetHandOrInventoryEntities(ent.Owner))
        {
            if (TryComp<GasTankComponent>(item, out var spare) && _eva.IsUsableSpare(item, spare, breather: ent))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the mob stands in bad air and should fetch a piece now, whatever else it
    /// is doing.
    /// </summary>
    public bool WantsGearForAir(Entity<MobEvaGearComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false)
            || !ent.Comp.DressOnBadAir
            || IsSealed(ent))
            return false;

        // On the way to a piece the mob crosses good air too, and still finishes the walk.
        if (HasClaim(ent))
            return true;

        return _timing.CurTime >= ent.Comp.NextSearch
            && (_timing.CurTime < ent.Comp.AheadUntil
                || !BreathableAt(ent, Transform(ent).Coordinates, ent.Comp.Contaminants))
            && ShouldDress(ent);
    }

    /// <summary>
    /// Notes that the tile the mob was about to step on stopped it. When that tile's air is what would hurt, the
    /// mob wants gear for a while, whatever it was on its way to.
    /// </summary>
    public void NoteStopped(EntityUid uid, EntityCoordinates ahead)
    {
        if (TryComp<MobEvaGearComponent>(uid, out var comp)
            && comp.DressOnBadAir
            && comp.AheadTime > 0f
            && !BreathableAt(uid, ahead, comp.Contaminants))
            comp.AheadUntil = _timing.CurTime + TimeSpan.FromSeconds(comp.AheadTime);
    }

    /// <summary>Whether the mob has a piece reserved that it has not put on yet, so it is on its way to one.</summary>
    public bool HasClaim(EntityUid mob)
    {
        if (!_claimsBy.TryGetValue(mob, out var items))
            return false;

        var now = _timing.CurTime;
        foreach (var item in items)
        {
            if (now < _claims[item].Until && Exists(item))
                return true;
        }

        return false;
    }

    /// <summary>Reserves the item for the mob until the given time.</summary>
    private void SetClaim(EntityUid item, EntityUid mob, TimeSpan until)
    {
        if (_claims.TryGetValue(item, out var old))
            UnlinkClaim(old.Mob, item);

        _claims[item] = (mob, until);
        if (!_claimsBy.TryGetValue(mob, out var items))
            _claimsBy[mob] = items = new HashSet<EntityUid>();

        items.Add(item);
    }

    /// <summary>Frees the item's reservation, whoever holds it.</summary>
    private void RemoveClaim(EntityUid item)
    {
        if (_claims.Remove(item, out var claim))
            UnlinkClaim(claim.Mob, item);
    }

    private void UnlinkClaim(EntityUid mob, EntityUid item)
    {
        if (_claimsBy.TryGetValue(mob, out var items) && items.Remove(item) && items.Count == 0)
            _claimsBy.Remove(mob);
    }

    /// <summary>
    /// Whether the mob should look for a piece now: it has a reason to dress, or lacks a piece it keeps on while it
    /// floats (nothing else would make it fetch magboots on a deck with gravity), and its last search is old enough.
    /// </summary>
    public bool WantsGear(Entity<MobEvaGearComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false)
            && _timing.CurTime >= ent.Comp.NextSearch
            && (ShouldDress(ent) || LacksKept((ent, ent.Comp)) && Floats((ent, ent.Comp), Transform(ent)));
    }

    /// <summary>Whether the mob lacks a piece it keeps on.</summary>
    private bool LacksKept(Entity<MobEvaGearComponent> ent)
    {
        foreach (var piece in ent.Comp.Keeps)
        {
            if (!Worn(ent, ent.Comp, piece))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the mob should look for a piece now because its hostile is where it cannot
    /// walk to.
    /// </summary>
    public bool WantsGearAway(Entity<MobEvaGearComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false)
            || !ent.Comp.DressOnHostileAway
            || _timing.CurTime < ent.Comp.NextSearch
            || !HostileAway((ent, ent.Comp), Transform(ent))
            || !ShouldDress(ent))
            return false;

        var veto = new MobGearAwayVetoEvent();
        RaiseLocalEvent(ent, ref veto);
        return !veto.Cancelled;
    }

    /// <summary>
    /// Whether the ship has been safe long enough for the crewman to put back gear it took from storage.
    /// </summary>
    public bool ShouldReturn(Entity<MobEvaGearComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false)
            && ent.Comp.ReturnGear
            && ent.Comp.Taken.Count > 0
            && !ShouldDress(ent)
            && _timing.CurTime >= ent.Comp.LastWanted + TimeSpan.FromSeconds(ent.Comp.ReturnDelay)
            && CanWalkBack(ent, ent.Comp);
    }

    /// <summary>Whether every storage the gear came from stands in air the mob can breathe without the gear.</summary>
    private bool CanWalkBack(EntityUid mob, MobEvaGearComponent comp)
    {
        foreach (var origin in comp.Taken.Values)
        {
            if (Exists(origin) && !BreathableAt(mob, Transform(origin).Coordinates, comp.Contaminants))
                return false;
        }

        return true;
    }

    /// <summary>The nearest free piece aboard for the first piece it lacks that has one. Reserves it for it.</summary>
    public bool TryFind(Entity<MobEvaGearComponent?> ent, out EntityUid item)
    {
        item = default;
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        var comp = ent.Comp;
        var now = _timing.CurTime;
        if (now < comp.NextSearch || HomeGrid(ent) is not { } grid)
            return false;

        var gear = Gear(grid, comp);
        var own = _transform.GetMapCoordinates(ent);
        // With no reason to dress only the pieces it keeps on are fetched.
        var dressing = ShouldDress(ent);
        bool? floating = null;
        foreach (var piece in comp.Pieces)
        {
            var kept = comp.Keeps.Contains(piece);
            if (Worn(ent, comp, piece)
                || !dressing && !kept
                || comp.FloatOnly.Contains(piece) && !(floating ??= NeedsFloatGear((ent, comp), grid))
                || !kept && comp.AfterSuit.Contains(piece) && !Worn(ent, comp, MobEvaPiece.Suit)
                || piece == MobEvaPiece.Helmet && FitOwnHelmet(ent, comp)
                || !HasRoom(ent, comp, piece))
                continue;

            var nearest = float.MaxValue;
            foreach (var candidate in gear)
            {
                if (!Exists(candidate)
                    || Classify(candidate, comp) != piece
                    || _claims.TryGetValue(candidate, out var claim)
                    && claim.Mob != ent.Owner && now < claim.Until && Exists(claim.Mob)
                    || _errands.RejectedFor(ent, candidate)
                    || _items.TryGetSupplyPoint(candidate, out var holder) && _errands.RejectedFor(ent, holder)
                    || !_items.IsFree(ent, candidate)
                    || Transform(candidate).GridUid != grid)
                    continue;

                var position = _transform.GetMapCoordinates(candidate);
                var distance = (position.Position - own.Position).Length();
                if (position.MapId != own.MapId || distance >= nearest)
                    continue;

                nearest = distance;
                item = candidate;
            }

            if (nearest == float.MaxValue)
                continue;

            SetClaim(item, ent, now + TimeSpan.FromSeconds(comp.ClaimTime));
            if (_ai.Tracing && Worn(ent, comp, MobEvaPiece.Suit) && Worn(ent, comp, MobEvaPiece.Helmet))
                _ai.TraceNote(ent, "eva", $"fetches {piece} though suited: {SealDetail(ent)}");
            return true;
        }

        item = default;
        comp.NextSearch = now + TimeSpan.FromSeconds(comp.SearchCooldown);
        return false;
    }

    /// <summary>Whether the mob may float: no gravity where it stands or on its home grid, or a hostile off the grid.</summary>
    private bool NeedsFloatGear(Entity<MobEvaGearComponent> ent, EntityUid home)
    {
        var xform = Transform(ent);
        return !HasGravity(xform.GridUid) && !HasGravity(xform.MapUid)
            || !HasGravity(home) && !HasGravity(Transform(home).MapUid)
            || ent.Comp.DressOnHostileAway && HostileAway(ent, xform);
    }

    /// <summary>What <see cref="IsSealed"/> reads, for the trace.</summary>
    private string SealDetail(EntityUid mob)
    {
        if (!TryComp<InternalsComponent>(mob, out var internals))
            return "no internals";

        var tank = internals.GasTankEntity is { } gasTank && TryComp<GasTankComponent>(gasTank, out var gas)
            ? $"tank {ToPrettyString(gasTank)} at {gas.Air.Pressure:0.#} kPa"
            : "no tank connected";
        return $"{tank}, {internals.BreathTools.Count} breath tools";
    }

    /// <summary>Frees the mob's claim on a piece it found and will not fetch, so the piece is open to the rest.</summary>
    public void ReleaseClaim(EntityUid mob, EntityUid item)
    {
        if (_claims.TryGetValue(item, out var claim) && claim.Mob == mob)
            RemoveClaim(item);
    }

    /// <summary>Frees the claim on a piece the mob failed to reach, and has it leave it alone for a while.</summary>
    public void FetchFailed(Entity<MobEvaGearComponent?> ent, EntityUid item)
    {
        ReleaseClaim(ent, item);
        if (Resolve(ent, ref ent.Comp, false))
            _errands.Reject(ent, item, TimeSpan.FromSeconds(ent.Comp.FetchFailWait));
    }

    /// <summary>The next piece of taken gear to put back, last put on first, and the storage it goes to.</summary>
    public bool TryFindReturn(Entity<MobEvaGearComponent?> ent, out EntityUid item, out EntityCoordinates coordinates)
    {
        item = default;
        coordinates = default;
        if (!Resolve(ent, ref ent.Comp, false) || !ShouldReturn(ent))
            return false;

        var comp = ent.Comp;
        var best = -1;
        foreach (var (taken, origin) in comp.Taken)
        {
            if (!_items.IsCarried(ent, taken) || !Exists(origin))
            {
                comp.Taken.Remove(taken);
                continue;
            }

            var order = Classify(taken, comp) is { } piece ? comp.Pieces.IndexOf(piece) : comp.Pieces.Count;
            if (order <= best)
                continue;

            best = order;
            item = taken;
            coordinates = _items.TakeSpot(origin);
        }

        return best >= 0;
    }

    /// <summary>
    /// Puts the piece in its hand on, in the first of its slots that takes it. What it displaces is taken off and
    /// remembered. Also puts back on something it took off earlier.
    /// </summary>
    public bool PutOn(Entity<MobEvaGearComponent?> ent, EntityUid item)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        var comp = ent.Comp;
        RemoveClaim(item);
        if (comp.Dropped.Remove(item, out var before))
            return _inventory.TryEquip(ent, item, before, silent: true) || PutOnFailed(ent, item, $"{before} refused it");

        if (Classify(item, comp) is not { } piece || !comp.Slots.TryGetValue(piece, out var slots))
            return PutOnFailed(ent, item, "no piece or no slot for it");

        // Taking a suit off drops what hangs from it, so everything worn is noted and put back after.
        _worn.Clear();
        if (_inventory.TryGetContainerSlotEnumerator(ent.Owner, out var all))
        {
            while (all.MoveNext(out var container))
            {
                if (container.ContainedEntity is { } worn)
                    _worn.Add((worn, container.ID));
            }
        }

        var why = "no slot";
        foreach (var slot in slots)
        {
            EntityUid? old = null;
            if (_inventory.TryGetSlotEntity(ent, slot, out var current))
            {
                if (Is(current.Value, piece, comp))
                    return PutOnFailed(ent, item, $"{piece} already worn in {slot}");

                if (!comp.Displaces.Contains(piece) && !GoesToHand(current.Value, piece, comp))
                {
                    why = $"{slot} holds {ToPrettyString(current.Value)}, not displaced";
                    continue;
                }

                if (!_inventory.TryUnequip(ent, slot, silent: true))
                {
                    why = $"{slot} would not give up {ToPrettyString(current.Value)}";
                    continue;
                }

                old = current;
            }

            var equipped = _inventory.TryEquip(ent, item, slot, silent: true);
            if (!equipped)
                why = $"{slot} refused it";
            if (!equipped && old != null)
                _inventory.TryEquip(ent, old.Value, slot, silent: true);

            foreach (var (worn, name) in _worn)
            {
                // A hood went back into its coat with the coat: it is no piece of its own to put on again.
                if (worn != old && Exists(worn) && !HasComp<AttachedClothingComponent>(worn)
                    && !_items.IsCarried(ent, worn))
                    _inventory.TryEquip(ent, worn, name, silent: true);
            }

            if (!equipped)
                continue;

            if (!comp.Keeps.Contains(piece) && _homes.TryGetValue(item, out var origin))
                comp.Taken[item] = origin;

            // A rifle the tank took the place of stays with it, in its hand.
            if (old != null && !(GoesToHand(old.Value, piece, comp) && _hands.TryPickupAnyHand(ent, old.Value)))
                comp.Dropped[old.Value] = slot;

            if (piece == MobEvaPiece.Suit)
                FitOwnHelmet(ent, comp);

            return true;
        }

        return PutOnFailed(ent, item, why);
    }

    /// <summary>Traces why a piece would not go on. Always false.</summary>
    private bool PutOnFailed(EntityUid mob, EntityUid item, string why)
    {
        if (_ai.Tracing)
            _ai.TraceNote(mob, "eva", $"put on {ToPrettyString(item)} failed: {why}");
        return false;
    }

    /// <summary>
    /// Takes a piece off and puts it in the storage it came from, then puts back on what it had displaced.
    /// </summary>
    public bool PutBack(Entity<MobEvaGearComponent?> ent, EntityUid item)
    {
        if (!Resolve(ent, ref ent.Comp, false)
            || !ent.Comp.Taken.TryGetValue(item, out var origin)
            || !Exists(origin)
            || !_interaction.InRangeUnobstructed(ent.Owner, origin))
            return false;

        var comp = ent.Comp;
        comp.Taken.Remove(item);
        if (!_items.IsCarried(ent, item))
            return true;

        if (_inventory.TryGetContainingSlot(item, out var slot))
        {
            if (!_inventory.TryUnequip(ent, slot.Name, silent: true))
                return false;
        }
        else
        {
            _mobInventory.Unstow(item);
        }

        _entityStorage.Insert(item, origin);
        foreach (var (dropped, name) in comp.Dropped)
        {
            if (!Exists(dropped))
            {
                comp.Dropped.Remove(dropped);
                continue;
            }

            var stored = _items.TryGetSupplyPoint(dropped, out var point);
            if (_inventory.TryGetSlotEntity(ent, name, out _)
                || !_items.IsFree(ent, dropped)
                || !_interaction.InRangeUnobstructed(ent.Owner, stored ? point : dropped)
                || !_items.OpenFor(ent, dropped))
                continue;

            _mobInventory.Unstow(dropped);
            if (_inventory.TryEquip(ent, dropped, name, silent: true))
                comp.Dropped.Remove(dropped);
        }

        // The last piece from this storage is back: shut it, as it found it.
        if (!comp.Taken.ContainsValue(origin))
            _entityStorage.TryCloseStorage(origin);

        return true;
    }

    /// <summary>
    /// Puts up the helmet of the suit it wears, tucking a hat under it where the suit allows, else taking off the hat
    /// or another coat's hood in its way. True when its head is covered after.
    /// </summary>
    private bool FitOwnHelmet(Entity<MobEvaGearComponent?> ent, MobEvaGearComponent comp)
    {
        if (!comp.Slots.TryGetValue(MobEvaPiece.Suit, out var suits)
            || !comp.Slots.TryGetValue(MobEvaPiece.Helmet, out var heads))
            return false;

        foreach (var slot in suits)
        {
            if (!_inventory.TryGetSlotEntity(ent, slot, out var suit)
                || !TryComp<ToggleableClothingComponent>(suit, out var toggleable)
                || toggleable.Container is not { } container)
                continue;

            foreach (var (attached, head) in toggleable.ClothingUids)
            {
                if (!heads.Contains(head) || !container.Contains(attached))
                    continue;

                if (_inventory.TryGetSlotEntity(ent, head, out var hat) && HasComp<ItemComponent>(hat))
                {
                    // A suit that keeps the hat under its helmet does it as the player's own pick does, and gives
                    // the hat back when the helmet comes down.
                    if (toggleable.ReplaceCurrentClothing)
                    {
                        _crewEva.TuckHatUnderHelmet(ent);
                        return Worn(ent, comp, MobEvaPiece.Helmet);
                    }

                    if (!_inventory.TryUnequip(ent, head, silent: true))
                        return false;

                    comp.Dropped[hat.Value] = head;
                }
                // Another garment's hood, still up: lowered, it goes back into its own coat.
                else if (hat != null && TryComp<AttachedClothingComponent>(hat, out var hood)
                         && hood.AttachedUid != suit)
                {
                    if (!_inventory.TryUnequip(ent, head, silent: true, force: true))
                        return false;
                }

                _crewEva.FitSuitHelmet(ent);
                return Worn(ent, comp, MobEvaPiece.Helmet);
            }
        }

        return false;
    }

    /// <summary>Whether the mob wears the piece. A helmet that breathes for it counts as a mask.</summary>
    private bool Worn(EntityUid mob, MobEvaGearComponent comp, MobEvaPiece piece)
    {
        if (!comp.Slots.ContainsKey(piece) || Find(mob, comp, piece) != null)
            return true;

        // A sealed helmet breathes for it as a mask does, so it needs no mask under it.
        if (piece != MobEvaPiece.Mask || !comp.Slots.TryGetValue(MobEvaPiece.Helmet, out var heads))
            return false;

        foreach (var head in heads)
        {
            if (_inventory.TryGetSlotEntity(mob, head, out var helmet) && HasComp<BreathToolComponent>(helmet.Value))
                return true;
        }

        return false;
    }

    /// <summary>Whether a slot for the piece is empty, or the piece may take the place of what is worn there.</summary>
    private bool HasRoom(EntityUid mob, MobEvaGearComponent comp, MobEvaPiece piece)
    {
        if (!comp.Slots.TryGetValue(piece, out var slots))
            return false;

        foreach (var slot in slots)
        {
            if (!_inventory.TryGetSlotContainer(mob, slot, out var container, out _))
                continue;

            if (container.ContainedEntity is not { } worn
                || comp.Displaces.Contains(piece)
                || GoesToHand(worn, piece, comp))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the piece moves this worn item, which is no piece itself, out of its slot into its hand.
    /// </summary>
    private bool GoesToHand(EntityUid worn, MobEvaPiece piece, MobEvaGearComponent comp)
    {
        return comp.ToHand.Contains(piece) && Classify(worn, comp) == null && !HasComp<GasTankComponent>(worn);
    }

    /// <summary>Whether the item does the piece's job when the mob wears it, judged by the mob's own gear rules.</summary>
    public bool Does(EntityUid mob, EntityUid item, MobEvaPiece piece)
    {
        return TryComp<MobEvaGearComponent>(mob, out var comp) && Is(item, piece, comp);
    }

    /// <summary>Whether the entity does the piece's job when worn.</summary>
    private bool Is(EntityUid uid, MobEvaPiece piece, MobEvaGearComponent comp)
    {
        return piece switch
        {
            MobEvaPiece.Suit or MobEvaPiece.Helmet => TryComp<PressureProtectionComponent>(uid, out var pressure)
                && pressure.LowPressureMultiplier >= comp.MinProtection,
            MobEvaPiece.Mask => HasComp<BreathToolComponent>(uid),
            MobEvaPiece.Tank => HasComp<GasTankComponent>(uid) && !HasComp<JetpackComponent>(uid),
            MobEvaPiece.Magboots => HasComp<MagbootsComponent>(uid),
            MobEvaPiece.Jetpack => HasComp<JetpackComponent>(uid),
            _ => false,
        };
    }

    /// <summary>Which piece a loose item is, if any. A suit's own helmet and an empty tank are none.</summary>
    private MobEvaPiece? Classify(EntityUid uid, MobEvaGearComponent comp)
    {
        if (HasComp<AttachedClothingComponent>(uid))
            return null;

        if (HasComp<JetpackComponent>(uid))
            return MobEvaPiece.Jetpack;

        if (TryComp<GasTankComponent>(uid, out var gas))
            return _eva.IsUsableSpare(uid, gas) ? MobEvaPiece.Tank : null;

        if (HasComp<MagbootsComponent>(uid))
            return MobEvaPiece.Magboots;

        if (!TryComp<ClothingComponent>(uid, out var clothing))
            return null;

        if (clothing.Slots.HasFlag(SlotFlags.MASK))
            return Is(uid, MobEvaPiece.Mask, comp) ? MobEvaPiece.Mask : null;

        if (!Is(uid, MobEvaPiece.Suit, comp))
            return null;

        if (clothing.Slots.HasFlag(SlotFlags.OUTERCLOTHING))
            return MobEvaPiece.Suit;

        return clothing.Slots.HasFlag(SlotFlags.HEAD) ? MobEvaPiece.Helmet : null;
    }

    /// <summary>
    /// The pressure gear lying on the ship or stored in its lockers, read again when the list is old.
    /// </summary>
    private List<EntityUid> Gear(EntityUid grid, MobEvaGearComponent comp)
    {
        var now = _timing.CurTime;
        if (_gear.TryGetValue(grid, out var known) && now < known.Until)
            return known.Items;

        Prune(now);
        var items = known.Items ?? new List<EntityUid>();
        items.Clear();
        var children = Transform(grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<ItemComponent>(child) && Classify(child, comp) != null)
                items.Add(child);
        }

        foreach (var point in _supply.GetPoints(grid))
        {
            if (TryComp(point, out TransformComponent? xform) && xform.GridUid == grid && _supply.IsPoint(point, xform))
                AddInside(point, point, SearchDepth, comp, items);
        }

        _gear[grid] = (now + TimeSpan.FromSeconds(comp.GearRefresh), items);
        if (_bare.Add(grid))
        {
            var suits = items.Count(item => Classify(item, comp) == MobEvaPiece.Suit);
            if (suits == 0)
                Log.Debug($"No pressure suit aboard {ToPrettyString(grid)}: its crew cannot dress for a hull breach.");
        }

        return items;
    }

    /// <summary>Forgets claims that ran out and what is known of deleted gear, storages and grids.</summary>
    private void Prune(TimeSpan now)
    {
        foreach (var (item, claim) in _claims)
        {
            if (now >= claim.Until || !Exists(item))
                RemoveClaim(item);
        }

        foreach (var (item, home) in _homes)
        {
            if (!Exists(item) || !Exists(home))
                _homes.Remove(item);
        }

        foreach (var grid in _gear.Keys)
        {
            if (!Exists(grid))
            {
                _gear.Remove(grid);
                _bare.Remove(grid);
            }
        }
    }

    /// <summary>
    /// Lists the gear inside a storage and notes that storage as each piece's home, for putting it back.
    /// </summary>
    private void AddInside(EntityUid uid, EntityUid point, int depth, MobEvaGearComponent comp, List<EntityUid> items)
    {
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return;

        foreach (var container in _container.GetAllContainers(uid, manager))
        {
            foreach (var child in container.ContainedEntities)
            {
                if (Classify(child, comp) != null)
                {
                    items.Add(child);
                    _homes[child] = point;
                }
                else if (depth > 1)
                {
                    AddInside(child, point, depth - 1, comp, items);
                }
            }
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_ai.Running)
            return;

        // The gear is checked once a second, so the walk that finds the due mobs is made every other tick, on the one
        // MobEvaSystem leaves free.
        if (_timing.CurTick.Value % WalkTicks == 0)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobEvaGearComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextToggle || !TryComp(uid, out TransformComponent? xform))
                continue;

            // One asleep stands still with nobody near, and a dead one's pack was seen to within a second of its death.
            var interval = HasComp<ActiveNPCComponent>(uid)
                ? _ai.Pace(uid, comp.ToggleInterval)
                : comp.ToggleInterval * AsleepSlowdown;
            comp.NextToggle = now + TimeSpan.FromSeconds(interval);
            Switch(uid, comp, xform);
        }

        // Any numob switches the magboots and jetpack it happens to wear: a capability, not a trait. Fetching the
        // gear stays with MobEvaGearComponent.
        var worn = EntityQueryEnumerator<ActiveNPCComponent, NumobComponent, TransformComponent>();
        while (worn.MoveNext(out var uid, out _, out var numob, out var xform))
        {
            if (now < numob.NextEvaToggle || HasComp<MobEvaGearComponent>(uid))
                continue;

            numob.NextEvaToggle = now + TimeSpan.FromSeconds(_ai.Pace(uid, _defaults.ToggleInterval * 2));
            Switch(uid, _defaults, xform);
        }
    }

    /// <summary>Slots and piece rules for a numob with no EVA gear handling of its own.</summary>
    private readonly MobEvaGearComponent _defaults = new();

    /// <summary>Turns the worn magboots and jetpack on or off for the gravity where the mob is.</summary>
    private void Switch(EntityUid uid, MobEvaGearComponent comp, TransformComponent xform)
    {
        if (!_mobState.IsAlive(uid))
        {
            // A downed mob flies nowhere, so its pack stops burning gas.
            if (Find(uid, comp, MobEvaPiece.Jetpack) is { } worn && TryComp<JetpackComponent>(worn, out var off))
                _jetpack.SetEnabled(worn, off, false, uid);

            return;
        }

        if (_ai.IsRestrained(uid))
            return;

        // Magboots are on wherever there is no gravity, deck or open space. A jetpack is for open space, and for a
        // sealed mob whose hostile is across it, so it can leave the deck.
        var gravity = HasGravity(xform.GridUid) || HasGravity(xform.MapUid);
        var magboots = Find(uid, comp, MobEvaPiece.Magboots);
        if (magboots != null)
        {
            var was = _toggle.IsActivated(magboots.Value);
            _toggle.TrySetActive(magboots.Value, !gravity, uid);
            if (_ai.Tracing && was != _toggle.IsActivated(magboots.Value))
            {
                var grid = xform.GridUid is { } on ? GetNetEntity(on).Id.ToString() : "none";
                _ai.TraceNote(uid, "eva", $"magboots {(was ? "off" : "on")}, gravity {gravity}, grid {grid}");
            }
        }

        if (Find(uid, comp, MobEvaPiece.Jetpack) is { } pack && TryComp<JetpackComponent>(pack, out var jetpack))
        {
            // The pack stays off on a deck that holds it. Where it floats it burns only while it is on its way
            // somewhere, or drifts and has to stop.
            var flying = !gravity
                && (xform.GridUid == null || magboots == null)
                && (comp.Braking
                    || TryComp<NPCSteeringComponent>(uid, out var steering)
                    && steering.Status == SteeringStatus.Moving
                    || TryComp<PhysicsComponent>(uid, out var body)
                    && body.LinearVelocity.LengthSquared() > comp.JetDriftSpeed * comp.JetDriftSpeed);
            _jetpack.SetEnabled(pack, jetpack, flying, uid);

            // A body in the air passes over all that can be climbed, machines and railings too. Over a deck the mob
            // is kept to the ways round them its paths take, or it stops inside a machine that no path leads out of.
            if (flying && HasComp<JetpackUserComponent>(uid) && TryComp<PhysicsComponent>(uid, out var flier))
                _physics.SetBodyStatus(uid, flier, xform.GridUid == null ? BodyStatus.InAir : BodyStatus.OnGround);
        }
    }

    /// <summary>Whether nothing holds the mob down: open space, or a deck with no gravity and no magboots.</summary>
    public bool Floats(Entity<MobEvaGearComponent> ent, TransformComponent xform)
    {
        return !HasGravity(xform.GridUid)
            && !HasGravity(xform.MapUid)
            && (xform.GridUid == null || Find(ent, ent.Comp, MobEvaPiece.Magboots) == null);
    }

    private bool HasGravity(EntityUid? uid)
    {
        return TryComp<GravityComponent>(uid, out var gravity) && gravity.Enabled;
    }

    private EntityUid? Find(EntityUid mob, MobEvaGearComponent comp, MobEvaPiece piece)
    {
        if (!comp.Slots.TryGetValue(piece, out var slots))
            return null;

        foreach (var slot in slots)
        {
            if (_inventory.TryGetSlotEntity(mob, slot, out var worn) && Is(worn.Value, piece, comp))
                return worn;
        }

        return null;
    }
}

/// <summary>
/// Raised on a mob about to fetch gear for a hostile it can't walk to; cancel it to keep the mob where it is, such
/// as a pilot at the shuttle console.
/// </summary>
[ByRefEvent]
public record struct MobGearAwayVetoEvent(bool Cancelled = false);
