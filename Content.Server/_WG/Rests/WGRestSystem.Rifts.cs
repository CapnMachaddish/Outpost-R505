using System.Linq;
using System.Numerics;
using Content.Server._FarHorizons.StarSystem;
using Content.Server._Mono.Cleanup;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.PlanetPois;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared._FarHorizons.StarSystem;
using Content.Shared._WG.PlanetPois;
using Content.Shared._WG.Rests;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Parallax;
using Content.Shared.Popups;
using Content.Shared.Salvage;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stacks;
using Robust.Server.GameStates;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._WG.Rests;

/// <summary>
/// Rifts and pockets: a Rest's rift carries a ship to its pocket for a piece of exotic matter; the rift there leads
/// back free.
/// </summary>
public sealed partial class WGRestSystem
{
    public const string RiftPrototype = "WGRift";
    private const string PocketParallax = "MonkeNebula";

    /// <summary>What a wreck behind a rift still has aboard: one found record of the lost worlds (LostWorlds).</summary>
    private static readonly EntProtoId WreckRecord = "WGLostWorldsScrapSpawnerCoda";

    /// <summary>How long a ship just through a rift is left alone by every rift: the jump, its cooldown and a margin.</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(45);

    /// <summary>How often a crew without the toll is told what the rift wants.</summary>
    private static readonly TimeSpan RefusalEvery = TimeSpan.FromSeconds(20);

    /// <summary>How far from a rift a ship comes out, so nobody arrives inside one.</summary>
    private const float ExitMin = 300f;
    private const float ExitMax = 450f;

    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private PvsOverrideSystem _pvs = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private StarSystemMapSystem _stars = default!;
    [Dependency] private WGPlanetPoiSystem _pois = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private ShipyardSystem _shipyard = default!;

    /// <summary>The title a crew is given for a hull it brings home.</summary>
    private static readonly EntProtoId SalvageTitle = "WGSalvageTitle";

    /// <summary>Hulls still to be loaded into pockets, one a second, so a pocket is not made in one long tick.</summary>
    private Queue<(MapId Map, ResPath Path, Vector2 At, ProtoId<WGWreckThemePrototype>? Theme)> _hulls = new();

    private List<Entity<MapGridComponent>> _inside = new();
    private TimeSpan _nextRifts;

    /// <summary>No drive works in a pocket: the only way out is the rift a ship came in by.</summary>
    private void OnPocketFtlAttempt(ref ConsoleFTLAttemptEvent args)
    {
        if (args.Cancelled || Transform(args.Uid).MapUid is not { } map || !HasComp<WGPocketComponent>(map))
            return;

        args.Cancelled = true;
        args.Reason = Loc.GetString("wg-rift-pocket-ftl-dead");
    }

    /// <summary>Opens a rift at a point: the way in at a Rest, or the way back from its pocket.</summary>
    public EntityUid OpenRift(MapCoordinates at, EntityUid rest, bool back)
    {
        // On the map itself, never a grid that happens to be there, or the rift would ride off with it.
        var uid = Spawn(RiftPrototype, new EntityCoordinates(_map.GetMap(at.MapId), at.Position));
        var rift = EnsureComp<WGRiftComponent>(uid);
        rift.Rest = rest;
        rift.Back = back;
        rift.Home = at.Position;
        // The way home asks nothing: nobody is stranded for want of a shard.
        if (back)
            rift.Toll = null;

        // Few and far apart, and a crew needs to see one from well past the usual view range.
        _pvs.AddGlobalOverride(uid);
        if (!back)
            Tint(uid, CompOrNull<WGRestComponent>(rest)?.Kind);
        return uid;
    }

    /// <summary>Gives a rift the colour of the pocket it opens on: its glow, and its mark on a scanner.</summary>
    private void Tint(EntityUid rift, ProtoId<WGPocketPrototype>? kind)
    {
        if (kind == null || !_proto.TryIndex(kind.Value, out var pocket) || pocket.RiftColor is not { } color)
            return;

        _lights.SetColor(rift, color);
        if (TryComp<Content.Server._Mono.Radar.RadarBlipComponent>(rift, out var blip))
            blip._radarColor = color;
    }

    /// <summary>The rift that stands in a Rest, if it has one.</summary>
    public EntityUid? RiftOf(EntityUid rest)
    {
        var rifts = EntityQueryEnumerator<WGRiftComponent>();
        while (rifts.MoveNext(out var uid, out var rift))
        {
            if (rift.Rest == rest && !rift.Back)
                return uid;
        }

        return null;
    }

    /// <summary>
    /// The pocket behind a Rest's rift, made the first time it is wanted: star, worlds, way back and wrecks.
    /// </summary>
    public Entity<WGPocketComponent> EnsurePocket(EntityUid rest, ProtoId<WGPocketPrototype>? want = null)
    {
        var pockets = EntityQueryEnumerator<WGPocketComponent>();
        while (pockets.MoveNext(out var uid, out var existing))
        {
            if (existing.Rest == rest)
                return (uid, existing);
        }

        // A kind asked for by name is for admins and tests; otherwise it is the one rolled when the Rest was placed.
        var placed = CompOrNull<WGRestComponent>(rest);
        WGPocketPrototype? kind;
        if (want != null)
            kind = _proto.Index(want.Value);
        else if (placed?.Kind is not { } rolled || !_proto.TryIndex(rolled, out kind))
            kind = PickPocket(rest);
        var map = _map.CreateMap(out var mapId);
        _metadata.SetEntityName(map, kind == null ? Loc.GetString("wg-rift-pocket-name") : Loc.GetString(kind.Name));
        EnsureComp<ParallaxComponent>(map).Parallax = kind?.Parallax ?? PocketParallax;
        Dirty(map, Comp<ParallaxComponent>(map));
        var pocket = AddComp<WGPocketComponent>(map);
        pocket.Rest = rest;
        pocket.Kind = kind == null ? (ProtoId<WGPocketPrototype>?) null : new ProtoId<WGPocketPrototype>(kind.ID);
        if (placed != null)
            placed.Kind = pocket.Kind;

        // The star stands at the middle of the map, so the way back stands off from it.
        pocket.Entry = kind == null ? Vector2.Zero : _random.NextAngle().ToWorldVec() * kind.RiftDistance;
        if (kind != null)
            _stars.SetSystem((map, EnsureComp<StarSystemMapComponent>(map)), kind.System);

        OpenRift(new MapCoordinates(pocket.Entry, mapId), rest, true);

        // Wrecks and derelicts load one a second (LoadHulls), within the nine seconds a ship takes to come through.
        var wrecks = _proto.EnumeratePrototypes<SalvageMapPrototype>().ToList();
        var count = _random.Next(3, 6);
        for (var i = 0; i < count && wrecks.Count > 0; i++)
        {
            var at = pocket.Entry + _random.NextAngle().ToWorldVec() * _random.NextFloat(600f, 1600f);
            _hulls.Enqueue((mapId, _random.Pick(wrecks).MapPath, at, null));
        }

        if (kind != null)
            LeaveDerelicts(mapId, pocket.Entry, kind);

        Sing(map, pocket);
        Log.Info($"Opened the pocket of {ToPrettyString(rest)} on map {mapId}.");
        return (map, pocket);
    }

    /// <summary>
    /// The named hulls adrift in a pocket: one of its kind's, further out than the salvage, torn open as a wreck is,
    /// with a found record aboard like the rest.
    /// </summary>
    private void LeaveDerelicts(MapId mapId, Vector2 entry, WGPocketPrototype kind)
    {
        var hulls = new List<ResPath>();
        foreach (var id in kind.Derelicts)
        {
            if (_proto.TryIndex(id, out var vessel) && vessel.ShuttlePath != default)
                hulls.Add(vessel.ShuttlePath);
        }

        if (hulls.Count == 0)
            return;

        var count = _random.Next(kind.MinDerelicts, kind.MaxDerelicts + 1);
        for (var i = 0; i < count; i++)
        {
            var at = entry + _random.NextAngle().ToWorldVec() * _random.NextFloat(1900f, 3200f);
            _hulls.Enqueue((mapId, _random.Pick(hulls), at, kind.DerelictTheme));
        }
    }

    /// <summary>Loads the next hull owed to a pocket: a salvage wreck as it is, a derelict torn open and marked as nobody's.</summary>
    private void LoadHulls()
    {
        if (!_hulls.TryDequeue(out var next) || !_map.MapExists(next.Map))
            return;

        if (!_mapLoader.TryLoadGrid(next.Map, next.Path, out var hull, offset: next.At, rot: _random.NextAngle()))
        {
            Log.Warning($"{next.Path} failed to load into a pocket.");
            return;
        }

        // Nobody is near it for a long while, and it is worth little until someone patches it.
        EnsureComp<CleanupImmuneComponent>(hull.Value);
        if (next.Theme is { } theme)
        {
            EnsureComp<WGDerelictComponent>(hull.Value);
            if (!_pois.WreckAdrift(hull.Value, theme, _random.NextFloat(0.2f, 0.35f)))
                return;
        }

        LeaveRecord(hull.Value);
    }

    /// <summary>Whether every hull owed to the pockets has been loaded.</summary>
    public bool Furnished => _hulls.Count == 0;

    /// <summary>
    /// Gives a derelict brought home to its salvager: a deed in their name and a title card that holds it. Returns the
    /// card.
    /// </summary>
    public EntityUid? GrantSalvage(EntityUid hull, EntityUid salvager)
    {
        if (!HasComp<WGDerelictComponent>(hull))
            return null;

        var card = Spawn(SalvageTitle, Transform(salvager).Coordinates);
        if (!_shipyard.GrantDeed(hull, card, Name(salvager)))
        {
            Del(card);
            return null;
        }

        RemComp<WGDerelictComponent>(hull);
        RemComp<CleanupImmuneComponent>(hull);
        _hands.PickupOrDrop(salvager, card);
        _popup.PopupEntity(Loc.GetString("wg-rift-salvage", ("ship", Name(hull))), salvager, salvager, PopupType.Large);
        Log.Info($"{ToPrettyString(salvager)} brought {ToPrettyString(hull)} home and holds its title.");
        return card;
    }

    /// <summary>Leaves a found record on an open deck tile of a wreck.</summary>
    private void LeaveRecord(Entity<MapGridComponent> wreck)
    {
        var open = new List<Vector2i>();
        var tiles = _map.GetAllTilesEnumerator(wreck, wreck.Comp);
        while (tiles.MoveNext(out var tile))
        {
            if (!_map.GetAnchoredEntitiesEnumerator(wreck, wreck.Comp, tile.Value.GridIndices).MoveNext(out _))
                open.Add(tile.Value.GridIndices);
        }

        if (open.Count > 0)
            SpawnAttachedTo(WreckRecord, _map.GridTileToLocal(wreck, wreck.Comp, _random.Pick(open)));
    }

    /// <summary>Where a rift's ships come out, or null if the place it leads is gone.</summary>
    public MapCoordinates? Exit(WGRiftComponent rift)
    {
        if (TerminatingOrDeleted(rift.Rest))
            return null;

        var offset = _random.NextAngle().ToWorldVec() * _random.NextFloat(ExitMin, ExitMax);
        if (rift.Back)
        {
            var xform = Transform(rift.Rest);
            return new MapCoordinates(_transform.GetWorldPosition(xform) + offset, xform.MapID);
        }

        var pocket = EnsurePocket(rift.Rest);
        return new MapCoordinates(pocket.Comp.Entry + offset, Comp<MapComponent>(pocket).MapId);
    }

    /// <summary>Whether a Rest's pocket has been opened yet.</summary>
    public bool IsOpen(EntityUid rest)
    {
        var pockets = EntityQueryEnumerator<WGPocketComponent>();
        while (pockets.MoveNext(out _, out var existing))
        {
            if (existing.Rest == rest)
                return true;
        }

        return false;
    }

    /// <summary>Sets the pocket a Rest's rift opens on, for admins. False once that pocket has been opened.</summary>
    public bool TrySetKind(EntityUid rest, ProtoId<WGPocketPrototype> kind)
    {
        if (IsOpen(rest) || !TryComp<WGRestComponent>(rest, out var comp) || !_proto.HasIndex(kind))
            return false;

        comp.Kind = kind;
        if (RiftOf(rest) is { } rift)
            Tint(rift, kind);
        return true;
    }

    /// <summary>
    /// The pocket kind a Rest opens on: by weight among those no other Rest of its map has, any once all are taken,
    /// none if none are written.
    /// </summary>
    private WGPocketPrototype? PickPocket(EntityUid rest)
    {
        var kinds = _proto.EnumeratePrototypes<WGPocketPrototype>().Where(k => k.Weight > 0f).OrderBy(k => k.ID).ToList();
        if (kinds.Count == 0)
            return null;

        var taken = new HashSet<string>();
        var map = Transform(rest).MapUid;
        var rests = EntityQueryEnumerator<WGRestComponent, TransformComponent>();
        while (rests.MoveNext(out var uid, out var other, out var xform))
        {
            if (uid != rest && other.Kind is { } kind && xform.MapUid == map)
                taken.Add(kind);
        }

        var free = kinds.Where(k => !taken.Contains(k.ID)).ToList();
        if (free.Count > 0)
            kinds = free;

        var pick = _random.NextFloat(0f, kinds.Sum(k => k.Weight));
        foreach (var kind in kinds)
        {
            pick -= kind.Weight;
            if (pick <= 0f)
                return kind;
        }

        return kinds[^1];
    }

    /// <summary>
    /// Carries a ship, and anything docked to it, through a rift. Returns false if she can't jump, has nowhere to
    /// come out or carries no toll.
    /// </summary>
    public bool PullThrough(EntityUid grid, Entity<WGRiftComponent> rift)
    {
        if (!TryComp<ShuttleComponent>(grid, out var shuttle) || HasComp<FTLComponent>(grid))
            return false;

        var group = new HashSet<EntityUid>();
        _shuttle.GetAllDockedShuttles(grid, group);
        group.Add(grid);

        var toll = rift.Comp.Toll == null ? null : TollAboard(group, rift.Comp.Toll);
        if (rift.Comp.Toll != null && toll == null)
        {
            Refuse(grid, group, rift);
            return false;
        }

        if (Exit(rift.Comp) is not { } exit || !_map.TryGetMap(exit.MapId, out var map))
            return false;

        _shuttle.FTLToCoordinates(grid, shuttle, new EntityCoordinates(map.Value, exit.Position), _random.NextAngle(),
            startupTime: 3f, hyperspaceTime: 6f);
        if (!HasComp<FTLComponent>(grid))
            return false;

        // Taken only once she is away.
        if (toll is { } piece && !_stacks.Use(piece, 1))
            QueueDel(piece);

        foreach (var member in group)
        {
            EnsureComp<WGRiftGraceComponent>(member).Until = _timing.CurTime + Grace;
        }

        Tell(group, "wg-rift-pull");
        // A derelict that goes home with a crew, under its own power or docked to their ship, is theirs.
        if (rift.Comp.Back)
        {
            foreach (var member in group)
            {
                if (HasComp<WGDerelictComponent>(member) && Aboard(group) is { } salvager)
                    GrantSalvage(member, salvager);
            }
        }

        // The chord the rift was holding resolves for everyone she carries.
        if (rift.Comp.Carried != null)
        {
            var crew = Filter.Empty();
            var aboard = EntityQueryEnumerator<ActorComponent, TransformComponent>();
            while (aboard.MoveNext(out _, out var actor, out var xform))
            {
                if (xform.GridUid is { } on && group.Contains(on))
                    crew.AddPlayer(actor.PlayerSession);
            }

            _audio.PlayGlobal(rift.Comp.Carried, crew, false);
        }

        Log.Info($"{ToPrettyString(grid)} was carried through a rift {(rift.Comp.Back ? "back to" : "to the pocket of")} {ToPrettyString(rift.Comp.Rest)}.");
        return true;
    }

    /// <summary>A stack of the toll somewhere aboard a ship or anything docked to it, in a hand, a locker or on the deck.</summary>
    private EntityUid? TollAboard(HashSet<EntityUid> group, string toll)
    {
        var stacks = EntityQueryEnumerator<StackComponent, TransformComponent>();
        while (stacks.MoveNext(out var uid, out var stack, out var xform))
        {
            if (xform.GridUid is { } on && group.Contains(on) && stack.StackTypeId == toll && stack.Count > 0)
                return uid;
        }

        return null;
    }

    /// <summary>Tells a crew, now and then, that the rift wants feeding before it will take them.</summary>
    private void Refuse(EntityUid grid, HashSet<EntityUid> group, Entity<WGRiftComponent> rift)
    {
        var now = _timing.CurTime;
        if (group.Any(member => rift.Comp.Refused.TryGetValue(member, out var again) && now < again))
            return;

        rift.Comp.Refused[grid] = now + RefusalEvery;
        Tell(group, "wg-rift-wants");
    }

    /// <summary>A player aboard any of a group of hulls: whoever the title of a salvaged one is written to.</summary>
    private EntityUid? Aboard(HashSet<EntityUid> group)
    {
        var aboard = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (aboard.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is { } on && group.Contains(on) && _mobs.IsAlive(uid))
                return uid;
        }

        return null;
    }

    private void Tell(HashSet<EntityUid> group, string message)
    {
        var aboard = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (aboard.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid is { } on && group.Contains(on))
                _popup.PopupEntity(Loc.GetString(message), uid, uid, PopupType.LargeCaution);
        }
    }

    private void UpdateRifts(TimeSpan now)
    {
        if (now < _nextRifts)
            return;

        const float period = 1f;
        _nextRifts = now + TimeSpan.FromSeconds(period);
        LoadHulls();
        BuildWorlds();
        var rifts = new List<Entity<WGRiftComponent, TransformComponent>>();
        var query = EntityQueryEnumerator<WGRiftComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var rift, out var xform))
        {
            rifts.Add((uid, rift, xform));
        }

        foreach (var rift in rifts)
        {
            Hold(rift, period, now);
        }
    }

    /// <summary>Whether a ship is still in its grace from its last trip through a rift.</summary>
    private bool InGrace(EntityUid grid, TimeSpan now)
    {
        if (!TryComp<WGRiftGraceComponent>(grid, out var grace))
            return false;

        if (grace.Until > now)
            return true;

        RemComp<WGRiftGraceComponent>(grid);
        return false;
    }

    /// <summary>Puts a rift back where it was opened if anything carried it off.</summary>
    private void KeepHome(Entity<WGRiftComponent, TransformComponent> rift)
    {
        if (rift.Comp2.MapUid is not { } map)
            return;

        if (rift.Comp2.ParentUid == map && (rift.Comp2.LocalPosition - rift.Comp1.Home).LengthSquared() < 0.25f)
            return;

        _transform.SetCoordinates(rift, rift.Comp2, new EntityCoordinates(map, rift.Comp1.Home), Angle.Zero);
    }

    /// <summary>Counts how long each ship has held inside a rift and carries through those that held long enough.</summary>
    private void Hold(Entity<WGRiftComponent, TransformComponent> rift, float elapsed, TimeSpan now)
    {
        KeepHome(rift);
        var at = _transform.GetMapCoordinates(rift, rift.Comp2);
        var radius = rift.Comp1.Radius;
        _inside.Clear();
        _map.FindGridsIntersecting(at.MapId, Box2.CenteredAround(at.Position, new Vector2(radius * 2f)), ref _inside, approx: true, includeMap: false);

        var holding = new Dictionary<EntityUid, float>();
        foreach (var grid in _inside)
        {
            if (!HasComp<ShuttleComponent>(grid) || HasComp<FTLComponent>(grid) || InGrace(grid, now)
                || (Vector2.Transform(grid.Comp.LocalAABB.Center, _transform.GetWorldMatrix(grid)) - at.Position).Length()
                > radius + grid.Comp.LocalAABB.Size.Length() / 2f)
                continue;

            var held = rift.Comp1.Holding.GetValueOrDefault(grid) + elapsed;
            if (held >= rift.Comp1.Dwell && PullThrough(grid, (rift.Owner, rift.Comp1)))
                continue;

            holding[grid] = held;
        }

        rift.Comp1.Holding = holding;
    }
}
