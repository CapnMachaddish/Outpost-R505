using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceVulpkanin;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Parallax;
using Content.Shared._WG.RaceChitinid;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceChitinid.DigIn;

/// <summary>
/// Digging in: a Chitinid digs a burrow in soft planet ground, and it and one friend wait out the weather in it. The
/// mound is always in sight, a shovel or a hard blow opens it, and it falls in once it has stood empty for long.
/// </summary>
/// <remarks>Digging and falling in are here, coming and going in Visitors, what works inside in
/// Actions, opening it by force in Opening.</remarks>
public sealed partial class WGBurrowSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedJointSystem _joints = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGChitinidBodySystem _body = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGSoftGroundSystem _ground = default!;

    private static readonly SoundSpecifier CaveIn = new SoundPathSpecifier("/Audio/Effects/break_stone.ogg");

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(2);

    /// <summary>Each player's one burrow, whichever body they are in.</summary>
    private readonly Dictionary<NetUserId, EntityUid> _owned = new();

    private TimeSpan _nextTick;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBurrowDiggerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGBurrowDiggerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGBurrowDiggerComponent, WGDigBurrowActionEvent>(OnAction);
        SubscribeLocalEvent<WGBurrowDiggerComponent, WGDigBurrowDoAfterEvent>(OnDug);
        SubscribeLocalEvent<WGBurrowComponent, ComponentInit>(OnBurrowInit);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _owned.Clear());
        InitializeVisitors();
        InitializeOpening();
        InitializeActions();
    }

    private void OnMapInit(Entity<WGBurrowDiggerComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGBurrowDiggerComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnBurrowInit(Entity<WGBurrowComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Inside = _containers.EnsureContainer<Container>(ent, WGBurrowComponent.ContainerId);
        ent.Comp.FallsAt = _timing.CurTime + ent.Comp.EmptyTime;
    }

    private void OnAction(Entity<WGBurrowDiggerComponent> ent, ref WGDigBurrowActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryDig(ent);
    }

    /// <summary>Starts digging where the body stands, or tells it why not.</summary>
    public bool TryDig(Entity<WGBurrowDiggerComponent> ent)
    {
        if (!CanDig(ent, out _, out _))
            return false;

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.DigTime, new WGDigBurrowDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _audio.PlayPvs(ent.Comp.Sound, ent);
        _body.Tell(ent, Loc.GetString("wg-chitinid-burrow-dig-start"));
        _body.Show(ent, Loc.GetString("wg-chitinid-burrow-dig-start-others", ("user", Identity.Entity(ent, EntityManager))));
        return true;
    }

    private void OnDug(Entity<WGBurrowDiggerComponent> ent, ref WGDigBurrowDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!CanDig(ent, out var ground, out var tile))
            return;

        var player = CompOrNull<ActorComponent>(ent)?.PlayerSession.UserId;
        var old = player is { } id ? _owned.GetValueOrDefault(id) : ent.Comp.Own;
        if (TryComp<WGBurrowComponent>(old, out var oldComp))
            FallIn((old.Value, oldComp));

        // Kept from here on: the terrain neither unloads this tile nor grows anything on it.
        _biome.WgPinTiles((ground.Owner, ground.Comp1), new[] { tile });
        var burrow = SpawnAttachedTo(ent.Comp.Burrow, _map.GridTileToLocal(ground.Owner, ground.Comp2, tile));
        var comp = Comp<WGBurrowComponent>(burrow);
        comp.Digger = ent;
        comp.Player = player;
        if (player is { } owner)
            _owned[owner] = burrow;
        else
            ent.Comp.Own = burrow;

        _appearance.SetData(burrow, WGBurrowVisuals.Ground, KindOf(ground, tile));
        _audio.PlayPvs(ent.Comp.Sound, burrow);
        _body.Tell(ent, Loc.GetString("wg-chitinid-burrow-dug"));
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):user} dug the burrow {ToPrettyString(burrow):entity}");
    }

    /// <summary>Whether a burrow can be dug where the body stands, telling it why not.</summary>
    private bool CanDig(Entity<WGBurrowDiggerComponent> ent, out Entity<BiomeComponent, MapGridComponent> ground, out Vector2i tile)
    {
        ground = default;
        tile = default;
        if (!_body.CanAct(ent))
            return false;

        // The ground check leaves out ships, stations and anyone in a seat, a locker or another burrow.
        string? refusal = null;
        if (!_hands.TryGetEmptyHand(ent, out _))
            refusal = "wg-chitinid-burrow-hands";
        else if (!_ground.TryGetGround(ent, out ground, out tile))
            refusal = "wg-chitinid-burrow-no-ground";
        else if (!_ground.Lasts(ground))
            refusal = "wg-chitinid-burrow-passing";
        else if (!_ground.CanDig(ground, tile))
            refusal = "wg-chitinid-burrow-hard";

        if (refusal == null)
            return true;

        _body.Tell(ent, Loc.GetString(refusal));
        return false;
    }

    private WGBurrowGround KindOf(Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile)
    {
        if (!_map.TryGetTileRef(ground.Owner, ground.Comp2, tile, out var tileRef))
            return WGBurrowGround.Soil;

        var id = _tiles[tileRef.Tile.TypeId].ID;
        if (id.Contains("Snow"))
            return WGBurrowGround.Snow;

        return id.Contains("Sand") ? WGBurrowGround.Sand : WGBurrowGround.Soil;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TickInterval;

        var fallen = new List<Entity<WGBurrowComponent>>();
        var burrows = EntityQueryEnumerator<WGBurrowComponent>();
        while (burrows.MoveNext(out var uid, out var burrow))
        {
            if (IsOccupied(burrow))
            {
                Ventilate((uid, burrow));
                continue;
            }

            // A burrow is no place to keep things: what was left in it lies on top once nobody is there.
            if (burrow.Inside.ContainedEntities.Count > 0)
                _containers.EmptyContainer(burrow.Inside, true, Transform(uid).Coordinates);

            if (_timing.CurTime >= burrow.FallsAt)
                fallen.Add((uid, burrow));
        }

        foreach (var burrow in fallen)
        {
            FallIn(burrow);
        }
    }

    /// <summary>Fresh air through the hole, as warm as the earth.</summary>
    private void Ventilate(Entity<WGBurrowComponent> ent)
    {
        if (_atmos.GetTileMixture(ent.Owner) is not { } outside || outside.Volume <= 0f)
            return;

        ent.Comp.Air.CopyFrom(outside);
        ent.Comp.Air.Multiply(WGBurrowComponent.Volume / outside.Volume);
        ent.Comp.Air.Volume = WGBurrowComponent.Volume;
        ent.Comp.Air.Temperature = Math.Clamp(outside.Temperature, ent.Comp.Coldest, ent.Comp.Hottest);
    }

    private bool IsOccupied(WGBurrowComponent burrow)
    {
        return burrow.Inside.ContainedEntities.Any(HasComp<WGInBurrowComponent>);
    }
}
