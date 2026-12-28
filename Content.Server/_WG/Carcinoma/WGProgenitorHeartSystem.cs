using System.Linq;
using Content.Server._WG.Contracts;
using Content.Server._WG.Dormancy;
using Content.Server._WG.Fauna;
using Content.Server._WG.LivingWorld;
using Content.Server._WG.Numob;
using Content.Shared._WG.Carcinoma;
using Content.Shared._WG.Caverns;
using Content.Shared._WG.LivingWorld;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.Audio;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Carcinoma;

/// <summary>Grows a harvestable ichor bladder while the crew holds the chamber against the heart's defenders.</summary>
public sealed partial class WGProgenitorHeartSystem : EntitySystem
{
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private WGDormancySystem _dormancy = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;
    [Dependency] private WGReactiveFloraSystem _flora = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private FaunaHelperSystem _fauna = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;

    private readonly List<EntityUid> _crew = new();
    private bool _armorNearby;
    private static readonly EntProtoId[] Reinforcements =
        { "WGHeartStalker", "WGHeartSpitter", "WGHeartHemophage", "WGHeartOsteoclast", "WGHeartLeukocyte" };

    private const int Interval = 30;
    private const int MaxPlayers = 8;
    private const int MinimumDraw = 10;
    private const int AvatarReserve = 100;
    private const string Ichor = "WGProgenitorIchor";
    private readonly List<Vector2i> _tiles = new();
    private TimeSpan _nextCheck;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGProgenitorHeartComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGProgenitorHeartComponent, InteractHandEvent>(OnHand);
        SubscribeLocalEvent<WGProgenitorHeartComponent, WGHarvestDoAfterEvent>(OnHarvest);
        SubscribeLocalEvent<WGProgenitorHeartComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<WGIchorBladderComponent, SolutionContainerChangedEvent>(OnBladderChanged);
        SubscribeLocalEvent<WGHeartDefenderComponent, MobGroupKeyEvent>(OnGroup);
        SubscribeLocalEvent<WGHeartDefenderComponent, RefreshMovementSpeedModifiersEvent>(OnSpeed);
        SubscribeLocalEvent<WGHeartDefenderComponent, MobStateChangedEvent>(OnDeath);
    }

    private void OnShutdown(Entity<WGProgenitorHeartComponent> ent, ref ComponentShutdown args)
    {
        _audio.Stop(ent.Comp.Heartbeat);
    }

    private void OnGroup(Entity<WGHeartDefenderComponent> ent, ref MobGroupKeyEvent args)
    {
        if (ent.Comp.Heart is { } heart)
            args.Name = $"WGHeart-{heart}";
    }

    /// <summary>A free hand buds a bladder or takes the amount already drawn. Only a successful pickup seals the vein.</summary>
    private void OnHand(Entity<WGProgenitorHeartComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !_mobs.IsAlive(args.User) || HasComp<WGHeartDefenderComponent>(args.User) ||
            !HasComp<HandsComponent>(args.User) || _hands.GetActiveHand(args.User) is not { HeldEntity: null })
            return;

        args.Handled = true;
        var heart = ent.Comp;
        CheckRecovery(ent);
        if (heart.Spent)
        {
            _popup.PopupEntity(RecoveryText(heart), ent.Owner, args.User);
            return;
        }

        if (!heart.Growing)
        {
            heart.Growing = true;
            heart.Attendants.Add(args.User);
            ShowBladder(ent);
            _popup.PopupEntity(Loc.GetString("wg-heart-buds"), ent.Owner, PopupType.Medium);
            return;
        }

        if (heart.Delivered < MinimumDraw)
        {
            _popup.PopupEntity(Loc.GetString("wg-heart-empty", ("minimum", MinimumDraw)), ent.Owner, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(2),
            new WGHarvestDoAfterEvent(), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    /// <summary>Only the first successful pickup seals the vein.</summary>
    private void OnHarvest(Entity<WGProgenitorHeartComponent> ent, ref WGHarvestDoAfterEvent args)
    {
        var heart = ent.Comp;
        if (args.Handled || args.Cancelled || !heart.Growing || heart.Delivered < MinimumDraw ||
            !_mobs.IsAlive(args.User) || _hands.GetActiveHand(args.User) is not { HeldEntity: null } ||
            !_interaction.InRangeUnobstructed(args.User, ent.Owner))
            return;

        args.Handled = true;
        var bladder = SpawnAttachedTo("WGIchorBladder", Transform(ent).Coordinates);
        if (!_solutions.TryGetDrainableSolution(bladder, out var solution, out var liquid) ||
            liquid.AvailableVolume < heart.Delivered ||
            !_solutions.TryAddReagent(solution.Value, Ichor, heart.Delivered) ||
            !_hands.TryPickup(args.User, bladder))
        {
            Del(bladder);
            return;
        }

        heart.Growing = false;
        heart.RecoverAt = _timing.CurTime + TimeSpan.FromHours(1);
        _appearance.SetData(ent, WGRegrowingHarvestVisuals.Harvested, true);
        heart.Attendants.Clear();
        ShowBladder(ent);
        Silence(ent);
        _popup.PopupEntity(Loc.GetString("wg-heart-sealed"), ent.Owner, PopupType.Medium);
    }

    /// <summary>Show a bud, three intermediate sizes and a full bladder on the heart.</summary>
    private void ShowBladder(Entity<WGProgenitorHeartComponent> ent)
    {
        var heart = ent.Comp;
        var level = !heart.Growing ? 0 : heart.Delivered >= heart.Waves[^1].Yield ? 5 :
            heart.Delivered >= 350 ? 4 : heart.Delivered >= 175 ? 3 : heart.Delivered >= 60 ? 2 : 1;
        _appearance.SetData(ent, StorageFillVisuals.FillLevel, level);
    }

    private void OnBladderChanged(Entity<WGIchorBladderComponent> ent, ref SolutionContainerChangedEvent args)
    {
        if (args.SolutionId != "ichor")
            return;

        var filled = args.Solution.Volume > 0;
        _ambient.SetAmbience(ent, filled);
        _appearance.SetData(ent, StorageFillVisuals.FillLevel, filled ? 1 : 0);
    }

    private string RecoveryText(WGProgenitorHeartComponent heart) =>
        Loc.GetString("wg-heart-dry", ("minutes", Math.Max(1, (int) Math.Ceiling((heart.RecoverAt!.Value - _timing.CurTime).TotalMinutes))));

    /// <summary>Restore a faint beat after half an hour and a fresh encounter after one hour.</summary>
    private void CheckRecovery(Entity<WGProgenitorHeartComponent> ent)
    {
        if (ent.Comp.RecoverAt is not { } ready)
            return;

        var remaining = ready - _timing.CurTime;
        if (remaining <= TimeSpan.Zero)
        {
            ent.Comp.RecoverAt = null;
            if (ent.Comp.RecoveringPulse)
                _ambient.SetVolume(ent, ent.Comp.BeatVolume);
            ent.Comp.RecoveringPulse = false;
            _appearance.SetData(ent, WGRegrowingHarvestVisuals.Harvested, false);
            ResetHeart(ent);
        }
        else if (!ent.Comp.RecoveringPulse && remaining <= TimeSpan.FromMinutes(30))
        {
            ent.Comp.RecoveringPulse = true;
            if (TryComp<AmbientSoundComponent>(ent, out var beat))
                ent.Comp.BeatVolume = beat.Volume;
            _ambient.SetVolume(ent, -18f);
            _ambient.SetAmbience(ent, true);
        }
    }

    private void OnExamine(Entity<WGProgenitorHeartComponent> ent, ref ExaminedEvent args)
    {
        var heart = ent.Comp;
        if (heart.Spent)
            args.PushMarkup(RecoveryText(heart));
        else if (!heart.Growing)
            args.PushMarkup(Loc.GetString("wg-heart-ready"));
        else
        {
            args.PushMarkup(Loc.GetString("wg-heart-status", ("drawn", heart.Delivered.ToString()),
                ("wave", heart.NextWave), ("waves", heart.Waves.Count)));
            if (heart.Avatar != null)
                args.PushMarkup(Loc.GetString("wg-heart-locked", ("reserve", AvatarReserve)));
        }
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + TimeSpan.FromSeconds(1);
        var query = EntityQueryEnumerator<WGProgenitorHeartComponent>();
        while (query.MoveNext(out var uid, out var heart))
        {
            foreach (var (tile, count) in heart.Broods)
                Hatch((uid, heart), tile, count);

            heart.Broods.Clear();
            Pump((uid, heart));
        }

        var defenders = EntityQueryEnumerator<WGHeartDefenderComponent>();
        while (defenders.MoveNext(out var guard, out var defender))
        {
            var quickened = InSignal((guard, defender));
            if (defender.Quickened == quickened)
                continue;

            defender.Quickened = quickened;
            _movement.RefreshMovementSpeedModifiers(guard);
        }
    }

    private void OnSpeed(Entity<WGHeartDefenderComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Quickened)
            args.ModifySpeed(1.2f);
    }

    /// <summary>Only the pack responds. Multiple conductors cannot stack or speed up the Avatar.</summary>
    private bool InSignal(Entity<WGHeartDefenderComponent> ent)
    {
        if (ent.Comp.Conductor || !HasComp<MobHiveComponent>(ent) || !_mobs.IsAlive(ent) ||
            !TryComp<WGProgenitorHeartComponent>(ent.Comp.Heart, out var heart))
            return false;

        foreach (var ally in heart.Defenders)
        {
            if (TryComp<WGHeartDefenderComponent>(ally, out var source) && source.Conductor &&
                !TerminatingOrDeleted(ally) && _mobs.IsAlive(ally) && _interaction.InRangeUnobstructed(ally, ent.Owner, 6f))
                return true;
        }

        return false;
    }

    private void OnDeath(Entity<WGHeartDefenderComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead ||
            ent.Comp.Heart is not { } uid || !TryComp<WGProgenitorHeartComponent>(uid, out var heart))
            return;

        if (heart.Avatar == ent.Owner)
        {
            heart.Avatar = null;
            if (heart.Growing)
                _popup.PopupEntity(Loc.GetString("wg-heart-unlocked"), uid, PopupType.Medium);
        }

        if (Transform(uid).GridUid is not { } grid || Transform(ent).GridUid != grid ||
            !TryComp<MapGridComponent>(grid, out var map))
            return;

        if (ent.Comp.Specimen is { } specimen)
        {
            ent.Comp.Specimen = null;
            SpawnAttachedTo(specimen, Transform(ent).Coordinates);
        }

        if (ent.Comp.BroodSize <= 0)
            return;

        heart.Broods.Add((_map.TileIndicesFor(grid, map, Transform(ent).Coordinates), ent.Comp.BroodSize));
        ent.Comp.BroodSize = 0;
    }

    /// <summary>Hatch once on open floor around the broodmother. Discard overflow.</summary>
    private void Hatch(Entity<WGProgenitorHeartComponent> ent, Vector2i centre, int count)
    {
        if (Transform(ent).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return;

        _fauna.GetFreeTiles(grid, map, centre, 1, FaunaTileShape.SquareNoCentre, _tiles);
        _random.Shuffle(_tiles);
        count = Math.Min(count, Math.Min(_tiles.Count, FreeSlots(ent.Comp)));
        for (var i = 0; i < count; i++)
            SpawnGuard(ent, "WGHeartSwarmer", _map.GridTileToLocal(grid, map, _tiles[i]));
    }

    /// <summary>Scale to the whole planet, but only use local bodies for hazards, pumping and wipes.</summary>
    private bool ScanPlayers(Entity<WGProgenitorHeartComponent> ent)
    {
        var heart = ent.Comp;
        var origin = _transform.GetMapCoordinates(ent.Owner);
        var map = Transform(ent).MapUid;
        var planet = map is { } layer ? _dormancy.PlanetOf(layer) : null;
        var attended = false;
        var lost = false;
        _crew.Clear();
        _armorNearby = false;
        heart.PlanetPlayers = 0;

        bool Nearby(EntityUid body)
        {
            var position = _transform.GetMapCoordinates(body);
            return origin.MapId == position.MapId && (position.Position - origin.Position).LengthSquared() <= 144f;
        }

        // A dead player can already be observing from a ghost by the next pump tick.
        foreach (var actor in heart.Attendants)
        {
            if (TerminatingOrDeleted(actor) || _mobs.IsDead(actor))
                lost = true;
        }

        heart.Attendants.RemoveWhere(actor => TerminatingOrDeleted(actor) || _mobs.IsDead(actor) ||
            !Nearby(Body(actor)));
        var actors = EntityQueryEnumerator<ActorComponent, MobStateComponent>();
        while (actors.MoveNext(out var actor, out var session, out var state))
        {
            if (session.PlayerSession.Status != SessionStatus.InGame ||
                HasComp<WGHeartDefenderComponent>(actor) || _mobs.IsDead(actor, state))
                continue;

            var body = Body(actor);
            if (Transform(body).MapUid is not { } playerMap ||
                playerMap != map && (planet == null || _dormancy.PlanetOf(playerMap) != planet))
                continue;

            var alive = _mobs.IsAlive(actor, state);
            if (alive && heart.PlanetPlayers < MaxPlayers)
                heart.PlanetPlayers++;

            if (!heart.Growing || !Nearby(body))
                continue;

            heart.Attendants.Add(actor);
            if (!alive)
                continue;

            _crew.Add(body);
            if (actor != body)
                _armorNearby = true;
            if (_interaction.InRangeUnobstructed(body, ent.Owner, 5f))
                attended = true;
        }

        if (lost && heart.Attendants.Count == 0)
        {
            ResetHeart(ent);
            _popup.PopupEntity(Loc.GetString("wg-heart-reclaimed"), ent.Owner, PopupType.MediumCaution);
        }

        return attended;
    }

    /// <summary>Keep the health bar and phase progress steady when people arrive or leave.</summary>
    private void ScaleAvatar(WGProgenitorHeartComponent heart)
    {
        if (heart.Avatar is not { } avatar || TerminatingOrDeleted(avatar) || !_mobs.IsAlive(avatar) ||
            !_thresholds.TryGetDeadThreshold(avatar, out var current) || current.Value <= 0 ||
            !TryComp<DamageableComponent>(avatar, out var damage))
            return;

        var target = heart.AvatarBaseHealth * (1f + 0.5f * Math.Max(0, heart.PlanetPlayers - 1));
        if (target <= 0 || target == current.Value)
            return;

        // Raise the ceiling before increasing damage, lower it only after reducing damage.
        if (target > current.Value)
            _thresholds.SetMobStateThreshold(avatar, target, MobState.Dead);
        if (damage.TotalDamage > 0)
            _damage.SetDamage(avatar, damage, damage.Damage * (target.Float() / current.Value.Float()));
        if (target < current.Value)
            _thresholds.SetMobStateThreshold(avatar, target, MobState.Dead);
    }

    private EntityUid Body(EntityUid actor)
    {
        if (TryComp<MechPilotComponent>(actor, out var pilot) && Exists(pilot.Mech))
            return pilot.Mech;
        if (TryComp<VehicleInteriorOccupantComponent>(actor, out var passenger) && Exists(passenger.Vehicle))
            return passenger.Vehicle;
        if (TryComp<RiderComponent>(actor, out var rider) && rider.Vehicle is { } vehicle && Exists(vehicle))
            return vehicle;

        return actor;
    }

    /// <summary>Start the next attempt with a full supply and no surviving pack. Keep previously posted orders.</summary>
    private void ResetHeart(Entity<WGProgenitorHeartComponent> ent)
    {
        var heart = ent.Comp;
        heart.Growing = false;
        ShowBladder(ent);
        foreach (var guard in heart.Defenders)
        {
            if (!TerminatingOrDeleted(guard) && _mobs.IsAlive(guard))
                QueueDel(guard);
        }

        heart.Defenders.Clear();
        heart.Avatar = null;
        heart.Broods.Clear();
        heart.Delivered = 0;
        heart.Seconds = 0;
        heart.NextWave = 0;
        heart.Heartbeat = _audio.Stop(heart.Heartbeat);
        _ambient.SetAmbience(ent, true);
        _lights.SetEnabled(ent, true);
    }

    private void Silence(Entity<WGProgenitorHeartComponent> ent)
    {
        ent.Comp.Heartbeat = _audio.Stop(ent.Comp.Heartbeat);
        _ambient.SetAmbience(ent, false);
        _lights.SetEnabled(ent, false);
    }

    /// <summary>Keep watching for a wipe until someone harvests the full bladder.</summary>
    public void Pump(Entity<WGProgenitorHeartComponent> ent)
    {
        var heart = ent.Comp;
        CheckRecovery(ent);
        if (heart.PendingOrders is { Count: > 0 } && _timing.CurTime >= heart.RetryOrdersAt)
            PostOrders(ent);

        if (!heart.Growing && heart.Avatar == null)
            return;

        var attended = ScanPlayers(ent);
        ScaleAvatar(heart);
        var total = heart.Waves[^1].Yield;
        if (!attended || heart.Delivered >= total)
            return;

        if (heart.Avatar is { } avatar && heart.Delivered >= total - AvatarReserve)
        {
            // Replace an Avatar removed without a death so the reserve stays obtainable.
            if (TerminatingOrDeleted(avatar))
                Defend(ent, new WGHeartWave { Guards = { "WGHeartAvatar" } }, replacement: true);
            return;
        }

        var index = heart.Seconds / Interval;
        var wave = heart.Waves[index];
        if (index == heart.NextWave)
        {
            if (!Defend(ent, wave))
                return;

            heart.NextWave++;
            _popup.PopupEntity(Loc.GetString("wg-heart-pulse", ("wave", heart.NextWave)), ent.Owner, PopupType.MediumCaution);
        }

        var start = index == 0 ? 0 : heart.Waves[index - 1].Yield;
        var target = start + FixedPoint2.New((wave.Yield - start) * (heart.Seconds % Interval + 1)) / Interval;
        var previous = heart.Delivered;
        if (heart.Avatar != null && target >= total - AvatarReserve)
        {
            target = total - AvatarReserve;
            _popup.PopupEntity(Loc.GetString("wg-heart-locked", ("reserve", AvatarReserve)), ent.Owner, PopupType.MediumCaution);
        }
        heart.Delivered = target;
        heart.Seconds++;
        ShowBladder(ent);
        React(ent, previous);
        Reinforce(ent);

        if (heart.Delivered >= heart.Waves[^1].Yield)
            _popup.PopupEntity(Loc.GetString("wg-heart-collect"), ent.Owner, PopupType.Medium);
    }

    /// <summary>Retry unavailable stations without duplicating accepted or expired offers.</summary>
    private void PostOrders(Entity<WGProgenitorHeartComponent> ent)
    {
        var pending = ent.Comp.PendingOrders ??= new(ent.Comp.Orders);
        ent.Comp.RetryOrdersAt = _timing.CurTime + TimeSpan.FromSeconds(15);
        var posted = pending.RemoveWhere(order => _contracts.PostOffer(order) != null);
        if (posted > 0)
            _popup.PopupEntity(Loc.GetString("wg-heart-orders", ("count", posted)), ent.Owner, PopupType.Medium);
    }

    /// <summary>Trigger each response when the growing bladder crosses its threshold.</summary>
    private void React(Entity<WGProgenitorHeartComponent> ent, FixedPoint2 previous)
    {
        if (ent.Comp.PendingOrders == null)
            PostOrders(ent);

        var total = ent.Comp.Waves[^1].Yield;
        bool Crossed(int percent)
        {
            var threshold = FixedPoint2.New(total * percent) / 100;
            return previous < threshold && ent.Comp.Delivered >= threshold;
        }

        if (Crossed(10))
            Accelerate(ent, 1.25f, "wg-heart-quickens");
        // Widen the pools and shorten the gaps as the crew commits to the deeper rewards.
        for (var percent = 20; percent < 100; percent++)
        {
            if (!Crossed(percent))
                continue;

            var perBand = percent >= 70 ? 3 : 2;
            if (percent is 20 or 40 or 60 or 70 or 80 or 90)
                WarnFloor(ent, "WGHeartAcidWarning", "wg-heart-acid", perBand, true);
            if (percent is 30 or 35 or 45 or 50 or 55 or 65 || percent >= 72 && percent % 2 == 0)
                WarnFloor(ent, "WGHeartTendrilWarning", "wg-heart-tendrils", perBand, false);
            if (percent is 25 or 37 or 48 or 56 or 64 or 71 or 77 or 83 or 89 or 95)
                RaisePustules(ent, percent < 40 ? 3 : percent < 70 ? 4 : 5);
        }

        if (Crossed(70))
            Accelerate(ent, 1.6f, "wg-heart-races");
        if (Crossed(100))
            Silence(ent);
    }

    /// <summary>Replace the idle ambience with one positional loop at the new tempo.</summary>
    private void Accelerate(Entity<WGProgenitorHeartComponent> ent, float pitch, LocId message)
    {
        _popup.PopupEntity(Loc.GetString(message), ent.Owner, PopupType.MediumCaution);
        if (!TryComp<AmbientSoundComponent>(ent, out var idle))
            return;

        _ambient.SetAmbience(ent, false, idle);
        _audio.Stop(ent.Comp.Heartbeat);
        var sound = idle.Sound;
        var parameters = sound.Params.WithLoop(true).WithVolume(idle.Volume)
            .WithMaxDistance(idle.Range).WithPitchScale(pitch);
        ent.Comp.Heartbeat = _audio.PlayPvs(sound, ent.Owner, parameters)?.Entity;
    }

    /// <summary>Track crew across the room, including players holding the approaches to the tap.</summary>
    private HashSet<Vector2i> CrewTiles(EntityUid grid, MapGridComponent map)
    {
        var crew = new HashSet<Vector2i>();
        foreach (var body in _crew)
            crew.Add(_map.TileIndicesFor(grid, map, Transform(body).Coordinates));

        return crew;
    }

    /// <summary>Spread each response across the inner floor, middle and rim, aiming at crew first.</summary>
    private void WarnFloor(EntityUid uid, EntProtoId marker, LocId message, int perBand, bool pool)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return;

        var centre = _map.TileIndicesFor(grid, map, xform.Coordinates);
        var crew = CrewTiles(grid, map);
        _fauna.GetFreeTiles(grid, map, centre, 10, FaunaTileShape.Square, _tiles, tile =>
        {
            if (tile == centre && !crew.Contains(tile) || (tile - centre).LengthSquared > 100 ||
                !_interaction.InRangeUnobstructed(uid, _map.GridTileToLocal(grid, map, tile), 10f))
                return false;

            foreach (var anchored in _map.GetAnchoredEntities(grid, map, tile))
            {
                if (HasComp<WGDigestiveAcidComponent>(anchored) || HasComp<WGReactiveFloraComponent>(anchored))
                    return false;
            }

            return true;
        });

        if (_tiles.Count == 0)
            return;

        _random.Shuffle(_tiles);
        _popup.PopupEntity(Loc.GetString(message), uid, PopupType.MediumCaution);
        for (var band = 0; band < 3; band++)
        {
            bool InBand(Vector2i tile) => (tile - centre).LengthSquared switch
            {
                <= 16 => band == 0,
                <= 49 => band == 1,
                _ => band == 2,
            };

            for (var i = 0; i < perBand; i++)
            {
                var index = _tiles.FindIndex(tile => InBand(tile) && crew.Contains(tile));
                if (index < 0 && _armorNearby)
                    index = _tiles.FindIndex(tile => InBand(tile) && crew.Any(c => (c - tile).LengthSquared <= 6));
                if (index < 0)
                    index = _tiles.FindIndex(InBand);
                if (index < 0)
                    break;

                var tile = _tiles[index];
                foreach (var target in _tiles)
                {
                    if ((target - tile).LengthSquared <= (pool ? 1 : 0))
                        SpawnAttachedTo(marker, _map.GridTileToLocal(grid, map, target));
                }
                _tiles.RemoveAll(other => (other - tile).LengthSquared < 9);
            }
        }
    }

    /// <summary>Space the bursts around the tap and skip blocked tiles.</summary>
    private void RaisePustules(EntityUid uid, int count)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return;

        var centre = _map.TileIndicesFor(grid, map, xform.Coordinates);
        _fauna.GetFreeTiles(grid, map, centre, 9, FaunaTileShape.SquareNoCentre, _tiles,
            tile => (tile - centre).LengthSquared is >= 1 and <= 81 &&
                _interaction.InRangeUnobstructed(uid, _map.GridTileToLocal(grid, map, tile), 9f));
        if (_tiles.Count == 0)
            return;

        _popup.PopupEntity(Loc.GetString("wg-heart-pustules"), uid, PopupType.MediumCaution);
        _random.Shuffle(_tiles);
        var crew = CrewTiles(grid, map);
        for (var i = 0; i < count && _tiles.Count > 0; i++)
        {
            var index = _tiles.FindIndex(tile => crew.Any(c => (c - tile).LengthSquared <= 4));
            var tile = _tiles[index < 0 ? 0 : index];
            var pod = SpawnAttachedTo("WGHeartPustule", _map.GridTileToLocal(grid, map, tile));
            _flora.Arm((pod, Comp<WGReactiveFloraComponent>(pod)));
            _tiles.RemoveAll(other => (other - tile).LengthSquared < 8);
        }
    }

    /// <summary>Pressure a crew between full waves without blocking collection on optional reinforcements.</summary>
    private void Reinforce(Entity<WGProgenitorHeartComponent> ent)
    {
        var wave = ent.Comp.NextWave;
        var gap = wave switch { >= 9 => 6, >= 6 => 10, _ => 15 };
        var second = ent.Comp.Seconds % Interval;
        if (wave < 3 || second == 0 || second % gap != 0)
            return;

        var count = wave switch { >= 9 => 5, >= 6 => 3, _ => 2 };
        Defend(ent, null, count);
    }

    /// <summary>Require the full primary wave. Reserve the rim for arrivals and keep a five-tile crew buffer.</summary>
    private bool Defend(Entity<WGProgenitorHeartComponent> ent, WGHeartWave? wave, int extras = 0, bool replacement = false)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var map))
            return false;

        var slots = FreeSlots(ent.Comp);
        var required = wave?.Guards.Count ?? 0;
        if (slots == 0 || slots < required)
            return false;

        if (!replacement && ent.Comp.Seconds >= 60)
            extras += ent.Comp.ExtraDefenders;

        var centre = _map.TileIndicesFor(grid, map, xform.Coordinates);
        var crew = CrewTiles(grid, map);
        _fauna.GetFreeTiles(grid, map, centre, 11, FaunaTileShape.SquareNoCentre, _tiles,
            tile => (tile - centre).LengthSquared is >= 100 and <= 121 &&
                !crew.Any(player => (player - tile).LengthSquared < 25) &&
                _interaction.InRangeUnobstructed(ent.Owner, _map.GridTileToLocal(grid, map, tile), 11f));
        if (_tiles.Count < required)
            return false;

        _random.Shuffle(_tiles);
        var count = Math.Min(Math.Min(_tiles.Count, slots), required + extras);
        for (var i = 0; i < count; i++)
        {
            var proto = i < required ? wave!.Guards[i] : Reinforcements[(i - required) % Reinforcements.Length];
            SpawnGuard(ent, proto, _map.GridTileToLocal(grid, map, _tiles[i]));
        }

        return true;
    }

    private int FreeSlots(WGProgenitorHeartComponent heart)
    {
        heart.Defenders.RemoveWhere(uid => TerminatingOrDeleted(uid) || !_mobs.IsAlive(uid));
        return Math.Max(0, heart.MaxAlive + heart.ExtraDefenders - heart.Defenders.Count);
    }

    private void SpawnGuard(Entity<WGProgenitorHeartComponent> ent, EntProtoId proto, EntityCoordinates coordinates)
    {
        var guard = SpawnAttachedTo(proto, coordinates);
        Comp<WGHeartDefenderComponent>(guard).Heart = ent.Owner;
        _groups.Refresh(guard);
        ent.Comp.Defenders.Add(guard);
        if (HasComp<WGHeartAvatarComponent>(guard))
        {
            ent.Comp.Avatar = guard;
            if (_thresholds.TryGetDeadThreshold(guard, out var health))
            {
                ent.Comp.AvatarBaseHealth = health.Value;
                ScaleAvatar(ent.Comp);
            }
        }
    }
}
