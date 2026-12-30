using System.Linq;
using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Server._WG.Lattice;
using Content.Server._WG.Performance;
using Content.Server.Administration.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Shared._WG.CodaSites;
using Content.Shared._WG.Lattice;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Server.Power.Components;
using Robust.Shared.Configuration;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.CodaSites;

/// <summary>The Coda's sites: places each once per Lattice map at round start and runs them. The mercy sites are in this file.</summary>
public sealed partial class WGCodaSiteSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _receiver = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private RejuvenateSystem _rejuvenate = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private WGGridLoadSystem _gridLoad = default!;
    [Dependency] private WGLatticeSystem _lattice = default!;
    [Dependency] private WGDriftMindSystem _driftMind = default!;
    [Dependency] private WGChoirSystem _choir = default!;

    private readonly HashSet<(EntityUid Map, string Site)> _placed = new();
    private readonly Dictionary<NetUserId, int> _hospiceVisits = new();

    /// <summary>Player characters who have died this round, in the order they first died.</summary>
    private readonly List<string> _dead = new();
    private TimeSpan _nextPlacement;
    private TimeSpan _nextTick;

    /// <summary>The silent grid music every site plays.</summary>
    private const string SilenceMusic = "WGCodaSilence";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<WGCodaRoutineComponent, MapInitEvent>(OnRoutineMapInit);
        InitializeFear();
        InitializeEcho();
        InitializeRefine();
        InitializeLighthouse();
        InitializeDepth();
    }

    private void Reset()
    {
        _placed.Clear();
        _placeTries.Clear();
        DropComing();
        _hospiceVisits.Clear();
        _hospiceSweeps.Clear();
        _dead.Clear();
        ResetFear();
        ResetRefine();
        ResetRoutines();
        ResetDepth();
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || !HasComp<ActorComponent>(args.Target))
            return;

        var name = Name(args.Target);
        if (!_dead.Contains(name))
            _dead.Add(name);
        if (TryComp<ActorComponent>(args.Target, out var actor))
            _deadUsers[name] = actor.PlayerSession.UserId;
    }

    /// <summary>The player characters who have died this round, in order. The keeper and the grave rocks read it.</summary>
    public IReadOnlyList<string> DeadThisRound() => _dead;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        Walk(frameTime, now);
        UpdateSongs(now);
        StepPlacement(now);
        if (now < _nextTick)
            return;

        _nextTick = now + TimeSpan.FromSeconds(1);
        UpdateLighthouses(now);
        UpdateLastAnchors(now);
        UpdateHospice(now);
        UpdateFallowstone(now);
        UpdateFear(now);
        UpdateEcho(now);
        UpdateRefine(now);
        UpdateRoutines(now);
        UpdateDepth(now);
    }

    /// <summary>How many times a site is tried before it is given up on for the round.</summary>
    private const int MaxPlaceTries = 3;

    /// <summary>Time between looks for sites to place, and before a site that found nowhere to go is tried again.</summary>
    private static readonly TimeSpan PlaceEvery = TimeSpan.FromSeconds(10);

    private readonly Dictionary<(EntityUid Map, string Site), (int Tries, TimeSpan Next)> _placeTries = new();

    /// <summary>
    /// The site on its way. Sites come one after another and each is loaded over many ticks: loaded whole, the largest
    /// stalled the server for seconds just after everybody had spawned.
    /// </summary>
    private (WGGridLoad Load, EntityUid Map, WGCodaSitePrototype Site)? _coming;

    /// <summary>Starts loading a site that is missing, or sets down the one that has finished.</summary>
    private void StepPlacement(TimeSpan now)
    {
        if (!_config.GetCVar(WGCodaSiteCVars.AutoPlace))
        {
            DropComing();
            return;
        }

        if (_coming is not { } coming)
        {
            if (now >= _nextPlacement && !BringOneMissing(now))
                _nextPlacement = now + PlaceEvery;
            return;
        }

        if (TerminatingOrDeleted(coming.Map))
        {
            DropComing();
        }
        else if (coming.Load.Finished)
        {
            _coming = null;
            SetDown(coming.Load, coming.Map, coming.Site, now);
        }
    }

    /// <summary>Gives up the site on its way.</summary>
    private void DropComing()
    {
        if (_coming is { } coming)
            _gridLoad.Abort(coming.Load);

        _coming = null;
    }

    /// <summary>Starts loading the first site a map is missing. False if there is none to load now.</summary>
    private bool BringOneMissing(TimeSpan now)
    {
        var fields = EntityQueryEnumerator<WGLatticeFieldComponent>();
        while (fields.MoveNext(out var map, out var field))
        {
            if (field.Anchors.Count == 0)
                continue;

            foreach (var site in _proto.EnumeratePrototypes<WGCodaSitePrototype>())
            {
                var (tries, next) = _placeTries.GetValueOrDefault((map, site.ID));
                if (_placed.Contains((map, site.ID)) || now < next)
                    continue;

                if (SiteOn(map, site.ID) != null)
                {
                    _placed.Add((map, site.ID));
                    continue;
                }

                if (TryFindPlace(map, site, out _))
                {
                    _coming = (_gridLoad.Begin(FileOf(site), wholeMap: site.WholeMap), map, site);
                    return true;
                }

                CountTry(map, site, tries + 1, now);
            }
        }

        return false;
    }

    /// <summary>Puts a site that has finished loading where it goes. One that couldn't be loaded that way is loaded whole.</summary>
    private void SetDown(WGGridLoad load, EntityUid map, WGCodaSitePrototype site, TimeSpan now)
    {
        // An admin may have placed it meanwhile.
        if (SiteOn(map, site.ID) != null)
        {
            _gridLoad.Abort(load);
            return;
        }

        // Looked for again, since a ship may stand there by now.
        if (load.Grid is { } grid && TryFindPlace(map, site, out var position)
            && _gridLoad.Place(load, new EntityCoordinates(map, position)))
        {
            SetUp(grid, map, site, position);
            _placed.Add((map, site.ID));
            Log.Info($"Loading {site.ID} took {load.SpentMs:0} ms over {load.Ticks} ticks, {load.WorstMs:0} ms in the longest.");
            return;
        }

        _gridLoad.Abort(load);
        if (load.State == WGGridLoadState.Failed && TryPlace(map, site, out _))
            _placed.Add((map, site.ID));
        else
            CountTry(map, site, _placeTries.GetValueOrDefault((map, site.ID)).Tries + 1, now);
    }

    /// <summary>Notes that a site couldn't be placed. It is tried a few times, then left for the round.</summary>
    private void CountTry(EntityUid map, WGCodaSitePrototype site, int tries, TimeSpan now)
    {
        _placeTries[(map, site.ID)] = (tries, now + PlaceEvery);
        if (tries < MaxPlaceTries)
            return;

        _placed.Add((map, site.ID));
        Log.Warning($"Gave up placing Coda site {site.ID} on {ToPrettyString(map)} after {tries} tries.");
    }

    /// <summary>A site's grid on a map, if it has been placed.</summary>
    public EntityUid? SiteOn(EntityUid map, string site)
    {
        var query = EntityQueryEnumerator<WGCodaSiteGridComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Site == site && xform.MapUid == map)
                return uid;
        }

        return null;
    }

    /// <summary>Loads a site whole, in this call, on a random bearing in its band, clear of every other grid.</summary>
    public bool TryPlace(EntityUid map, WGCodaSitePrototype site, out EntityUid grid)
    {
        grid = default;
        if (!TryFindPlace(map, site, out var position))
            return false;

        if (site.WholeMap)
        {
            if (!TryLoadWholeMap(map, FileOf(site), position, out grid))
                return false;
        }
        else
        {
            if (!_mapLoader.TryLoadGrid(Comp<MapComponent>(map).MapId, FileOf(site), out var loaded, offset: position))
                return false;

            grid = loaded.Value.Owner;
        }

        SetUp(grid, map, site, position);
        return true;
    }

    /// <summary>A random bearing in a site's band, clear of every other grid.</summary>
    private bool TryFindPlace(EntityUid map, WGCodaSitePrototype site, out Vector2 position)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            position = _random.NextAngle().ToVec() * _random.NextFloat(site.MinDistance, site.MaxDistance);
            if (_lattice.Locate(map, position).Band >= site.Band && Clear(map, position, site.Clearance))
                return true;
        }

        position = default;
        Log.Warning($"Found no clear place for Coda site {site.ID} on {ToPrettyString(map)}.");
        return false;
    }

    /// <summary>The file a site is loaded from. A site with variants is a different one of them each time.</summary>
    private Robust.Shared.Utility.ResPath FileOf(WGCodaSitePrototype site)
    {
        return site.Variants.Count == 0 ? site.Map : _random.Pick(site.Variants.Prepend(site.Map).ToList());
    }

    /// <summary>Makes a grid just loaded into the site it is, where it stands.</summary>
    private void SetUp(EntityUid grid, EntityUid map, WGCodaSitePrototype site, Vector2 position)
    {
        EnsureComp<WGCodaSiteGridComponent>(grid).Site = site.ID;
        // Sites stand far from anyone for most of the round, with no IFF and no APCs: grid cleanup would take them.
        EnsureComp<CleanupImmuneComponent>(grid);
        // Silent: the site's own music is nothing, so ambient music doesn't fall back to the biome's.
        var music = EnsureComp<Content.Shared._Crescent.Vessel.VesselMusicComponent>(grid);
        music.AmbientMusicPrototype = SilenceMusic;
        Dirty(grid, music);
        if (site.Kind == "Echo")
        {
            EnsureComp<WGEchoStationComponent>(grid);
            // It isn't Central to anything that looks for Central: the Lattice's map, ordnance, the Monolith's sale.
            // The Lattice can look before the Echo decays, and took this copy for the sector's centre.
            RemComp<Content.Server.Station.Components.BecomesStationComponent>(grid);
        }
        else if (site.Kind == "Hospice")
            PrepareHospice(grid);
        else if (site.Kind == "Lighthouse")
            PrepareLighthouse(grid);
        else if (site.Kind == "Fallowstone")
            PrepareFallowstone(grid);
        PrepareSong(grid, site);
        Log.Info($"Coda site {site.ID} placed at {position} on {ToPrettyString(map)}.");
    }

    /// <summary>
    /// Loads a whole map file on a scratch map, initialised so everything in it is set up, then moves its grids onto the
    /// target map round a point, its largest grid on the point.
    /// </summary>
    public bool TryLoadWholeMap(EntityUid map, Robust.Shared.Utility.ResPath path, Vector2 position, out EntityUid grid)
    {
        grid = default;
        var options = new Robust.Shared.EntitySerialization.DeserializationOptions { InitializeMaps = true };
        if (!_mapLoader.TryLoadMap(path, out var scratch, out var grids, options))
            return false;

        if (grids.Count == 0)
        {
            Del(scratch.Value.Owner);
            return false;
        }

        var largest = grids.MaxBy(g => g.Comp.LocalAABB.Size.LengthSquared());
        var origin = _transform.GetWorldPosition(largest);
        foreach (var loaded in grids)
        {
            var offset = _transform.GetWorldPosition(loaded) - origin;
            _transform.SetCoordinates(loaded, new EntityCoordinates(map, position + offset));
            EnsureComp<CleanupImmuneComponent>(loaded);
        }

        Del(scratch.Value.Owner);
        grid = largest.Owner;
        return true;
    }

    private bool Clear(EntityUid map, Vector2 position, float clearance)
    {
        var grids = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
        while (grids.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid == map && (_transform.GetWorldPosition(xform) - position).Length() < clearance)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Every player with a living body. Ghosts and admin observers are nobody to the sites: nothing aboard sees,
    /// hears, follows, calls or presses on them.
    /// </summary>
    private IEnumerable<(ICommonSession Session, EntityUid Mob)> Players()
    {
        foreach (var (session, mob) in Watchers())
        {
            if (IsVisitor(mob))
                yield return (session, mob);
        }
    }

    /// <summary>Everyone looking on, ghosts included: for what is only played to them, never for what a site does.</summary>
    private IEnumerable<(ICommonSession Session, EntityUid Mob)> Watchers()
    {
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity is { } mob)
                yield return (session, mob);
        }
    }

    /// <summary>Someone a site takes notice of: a living body, not a ghost or an admin observer.</summary>
    private bool IsVisitor(EntityUid mob)
    {
        return !HasComp<Content.Shared.Ghost.GhostComponent>(mob) && HasComp<Content.Shared.Mobs.Components.MobStateComponent>(mob)
            && !_mobState.IsDead(mob);
    }

    // The Lighthouse.

    private void UpdateLighthouses(TimeSpan now)
    {
        var houses = EntityQueryEnumerator<WGLighthouseComponent, TransformComponent>();
        while (houses.MoveNext(out var grid, out var house, out var xform))
        {
            if (now >= house.NextBeacon)
            {
                house.NextBeacon = now + house.BeaconEvery;
                var bearing = _transform.GetWorldPosition(xform);
                var degrees = (int) MathF.Round(MathF.Atan2(bearing.X, bearing.Y) * 180f / MathF.PI + 360f) % 360;
                _radio.SendRadioMessage(grid, Loc.GetString("wg-codasite-lighthouse-beacon", ("bearing", degrees),
                    ("km", (int) (bearing.Length() / 1000f))), "Common", grid);
            }

            // Carried off asleep, or gone altogether, they are no longer anyone to greet on waking.
            house.Sleepers.RemoveWhere(s => TerminatingOrDeleted(s) || Transform(s).GridUid != grid);
            // A sleeper who wakes aboard finds the keeper over them.
            foreach (var (session, mob) in Players())
            {
                if (Transform(mob).GridUid != grid)
                    continue;

                if (HasComp<SleepingComponent>(mob))
                    house.Sleepers.Add(mob);
                else if (house.Sleepers.Remove(mob))
                    KeeperGreets(grid, mob, session);
            }
        }
    }

    private void KeeperGreets(EntityUid grid, EntityUid sleeper, ICommonSession session)
    {
        var keepers = EntityQueryEnumerator<WGLighthouseKeeperComponent, TransformComponent>();
        while (keepers.MoveNext(out var keeper, out _, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            // He leaves his round to stand by the bed, on clear floor, and takes it up again from there.
            if (TryComp<WGCodaRoutineComponent>(keeper, out var routine))
                Halt((keeper, routine));
            _transform.SetCoordinates(keeper, SafeSpot(Transform(sleeper).Coordinates.Offset(new Vector2(0f, 1f)), 2));
            _rotate.TryFaceCoordinates(keeper, _transform.GetWorldPosition(sleeper));
            _chat.TrySendInGameICMessage(keeper, Loc.GetString("wg-codasite-keeper-woke"), InGameICChatType.Whisper, false);
            _popup.PopupEntity(Loc.GetString("wg-codasite-keeper-standing"), sleeper, session, PopupType.MediumCaution);
            return;
        }
    }

    // The Last Anchor.

    private void UpdateLastAnchors(TimeSpan now)
    {
        var anchors = EntityQueryEnumerator<WGLastAnchorComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (anchors.MoveNext(out var uid, out var anchor, out var receiver, out var xform))
        {
            // First seen: it begins its cycle holding.
            if (anchor.NextSwitch == TimeSpan.Zero)
            {
                anchor.NextSwitch = now + anchor.HoldTime;
                _receiver.SetNeedsPower(uid, !anchor.Holding, receiver);
                continue;
            }

            if (now >= anchor.NextSwitch)
            {
                anchor.Holding = !anchor.Holding;
                anchor.NextSwitch = now + (anchor.Holding ? anchor.FedHold ?? anchor.HoldTime : anchor.FailTime);
                anchor.FedHold = null;
                // It holds while it has power, and on its own grid nothing else powers it.
                _receiver.SetNeedsPower(uid, !anchor.Holding, receiver);
                SetSiteLights(xform.GridUid, anchor, anchor.Holding);
                AnchorTurned(uid, anchor.Holding);
                // Its singers go wrong for as long as it fails.
                if (anchor.Holding)
                    ReleaseSong(xform.GridUid);
                else
                    TurnSong(xform.GridUid, 1f);
            }

            if (anchor.Holding || now < anchor.NextDrift)
                continue;

            anchor.NextDrift = now + TimeSpan.FromSeconds(5);
            var centre = _transform.GetWorldPosition(xform);
            foreach (var (session, mob) in Players())
            {
                if (Transform(mob).MapUid != xform.MapUid || (_transform.GetWorldPosition(mob) - centre).Length() > anchor.Range)
                    continue;

                _driftMind.Add(mob, anchor.Drift, WGDriftFlavour.Unmooring);
            }
        }
    }

    /// <summary>A site's own lit fittings go out while its anchor fails, and the same ones come back. Visitors' lights are theirs.</summary>
    private void SetSiteLights(EntityUid? grid, WGLastAnchorComponent anchor, bool on)
    {
        if (on)
        {
            foreach (var uid in anchor.Darkened)
            {
                if (!TerminatingOrDeleted(uid))
                    _light.SetEnabled(uid, true);
            }

            anchor.Darkened.Clear();
            return;
        }

        if (grid == null)
            return;

        var lights = EntityQueryEnumerator<Robust.Server.GameObjects.PointLightComponent, TransformComponent>();
        while (lights.MoveNext(out var uid, out var light, out var xform))
        {
            // Only what was burning: a broken or unlit fitting stays dark when the rest come back.
            if (xform.ParentUid != grid || !xform.Anchored || !light.Enabled || HasComp<WGLastAnchorComponent>(uid))
                continue;

            _light.SetEnabled(uid, false);
            anchor.Darkened.Add(uid);
        }
    }

    // The Hospice.

    private void UpdateHospice(TimeSpan now)
    {
        SweepHospiceGang(now);
        var cots = EntityQueryEnumerator<WGHospiceCotComponent, StrapComponent>();
        while (cots.MoveNext(out var uid, out var cot, out var strap))
        {
            var patient = strap.BuckledEntities.FirstOrDefault();
            if (patient == default)
            {
                cot.Patient = null;
                continue;
            }

            if (cot.Patient != patient)
            {
                cot.Patient = patient;
                cot.Since = now;
                cot.Treated = false;
                continue;
            }

            if (cot.Treated || now - cot.Since < cot.HealTime || _mobState.IsDead(patient))
                continue;

            cot.Treated = true;
            _rejuvenate.PerformRejuvenate(patient, staff: false);
            _driftMind.Add(patient, cot.Drift, WGDriftFlavour.Unmooring);
            _popup.PopupEntity(Loc.GetString("wg-codasite-hospice-healed"), patient, patient, PopupType.Medium);
            MarkHealed(patient, uid);

            if (!TryComp<ActorComponent>(patient, out var actor))
                continue;

            var visits = _hospiceVisits.GetValueOrDefault(actor.PlayerSession.UserId) + 1;
            _hospiceVisits[actor.PlayerSession.UserId] = visits;
            _hospiceNames[actor.PlayerSession.UserId] = Name(patient);
            if (visits == cot.SongOnVisit)
                _choir.Offer(actor.PlayerSession, patient);
        }
    }
}
