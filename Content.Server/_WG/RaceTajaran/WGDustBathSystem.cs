using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Server._WG.Foraging;
using Content.Server._WG.GroundCover;
using Content.Server._WG.Liquids;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Decals;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.GroundCover;
using Content.Shared._WG.RaceTajaran;
using Content.Shared._WG.Warmth;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared._White.Standing;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceTajaran;

/// <summary>
/// A roll in snow, sand or ash. It dries the fur, rubs fresh blood off the outside, and in snow takes the heat out of a
/// body that is running hot. It washes nothing: evidence, scent, acid and the body's normal temperature stay as they are.
/// </summary>
public sealed partial class WGDustBathSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedLayingDownSystem _laying = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private WGCoatingSystem _coating = default!;
    [Dependency] private WGForagingSystem _foraging = default!;
    [Dependency] private WGGroundCoverSystem _cover = default!;
    [Dependency] private WolfmedBodyTemperatureSystem _core = default!;

    private static readonly ProtoId<WGDustGroundPrototype> Snow = "WGDustSnow";

    private const string MarkDecal = "splatter";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGDustBathComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGDustBathComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGDustBathComponent, WGDustBathActionEvent>(OnAction);
        SubscribeLocalEvent<WGDustBathComponent, DoAfterAttemptEvent<WGDustBathDoAfterEvent>>(OnBatheAttempt);
        SubscribeLocalEvent<WGDustBathComponent, WGDustBathDoAfterEvent>(OnBathed);
        SubscribeLocalEvent<WGDustBathComponent, ExaminedEvent>(OnExamined);
    }

    private void OnMapInit(Entity<WGDustBathComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGDustBathComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnAction(Entity<WGDustBathComponent> ent, ref WGDustBathActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryBathe(ent);
    }

    /// <summary>Drops the body and starts the roll, or says why not.</summary>
    public bool TryBathe(Entity<WGDustBathComponent> ent)
    {
        WGDustGroundPrototype? ground = null;
        var refusal = Refusal(ent);
        if (refusal == null && !TryGetGround(ent, out ground, out _, out _))
            refusal = "wg-dust-bath-no-ground";

        if (refusal == null && !_standing.IsDown(ent) && !_laying.TryLieDown(ent))
            refusal = "wg-dust-bath-cant";

        if (refusal != null || ground == null)
        {
            _popup.PopupEntity(Loc.GetString(refusal ?? "wg-dust-bath-no-ground"), ent, ent);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, new WGDustBathDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            MultiplyDelay = false,
            AttemptFrequency = AttemptFrequency.EveryTick,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _audio.PlayPvs(ent.Comp.Sound, ent);
        _popup.PopupEntity(Loc.GetString("wg-dust-bath-start", ("user", Identity.Entity(ent, EntityManager)),
            ("ground", Loc.GetString(ground.Name))), ent);
        return true;
    }

    private void OnBatheAttempt(Entity<WGDustBathComponent> ent, ref DoAfterAttemptEvent<WGDustBathDoAfterEvent> args)
    {
        if (!_standing.IsDown(ent))
            args.Cancel();
    }

    private void OnBathed(Entity<WGDustBathComponent> ent, ref WGDustBathDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || Refusal(ent) != null
            || !TryGetGround(ent, out var ground, out var map, out var tile))
            return;

        args.Handled = true;
        ent.Comp.NextBath = _timing.CurTime + ent.Comp.Wait;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Wait);

        Dry(ent);
        _coating.RubOffFresh(ent);
        if (ground.Cools)
            Cool(ent);

        LeaveMark(ent, map, tile, ground);
        ent.Comp.Dusted = ground.ID;
        ent.Comp.DustedUntil = _timing.CurTime + ent.Comp.DustedFor;
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _popup.PopupEntity(Loc.GetString("wg-dust-bath-done", ("ground", Loc.GetString(ground.Name))), ent, ent);
        _laying.TryStandUp(ent);
    }

    private string? Refusal(Entity<WGDustBathComponent> ent)
    {
        if (!_mobState.IsAlive(ent) || !_blocker.CanInteract(ent, null)
            || HasComp<SleepingComponent>(ent) || HasComp<StunnedComponent>(ent) || HasComp<KnockedDownComponent>(ent)
            || HasComp<WolfmedDownedComponent>(ent) || TryComp<BuckleComponent>(ent, out var buckle) && buckle.Buckled)
            return "wg-dust-bath-cant";

        if (TryComp<CuffableComponent>(ent, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-dust-bath-cuffed";

        if (_inventory.TryGetSlotEntity(ent, "outerClothing", out var suit) && HasComp<PressureProtectionComponent>(suit))
            return "wg-dust-bath-suit";

        return _timing.CurTime < ent.Comp.NextBath ? "wg-dust-bath-too-soon" : null;
    }

    /// <summary>The snow, sand or ash of a world that a body lies on itself, not on a hull, a floor or a seat.</summary>
    private bool TryGetGround(EntityUid uid, [NotNullWhen(true)] out WGDustGroundPrototype? ground,
        out Entity<MapGridComponent> map, out Vector2i tile)
    {
        ground = null;
        map = default;
        tile = default;
        var xform = Transform(uid);
        if (xform.MapUid is not { } world || xform.GridUid != world || xform.ParentUid != world
            || !TryComp<BiomeComponent>(world, out var biome) || !TryComp<MapGridComponent>(world, out var grid))
            return false;

        map = (world, grid);
        tile = _map.TileIndicesFor(world, grid, xform.Coordinates);
        if (!_foraging.IsDryGround((world, biome, grid), tile) || !_map.TryGetTileRef(world, grid, tile, out var tileRef))
            return false;

        // Snow that fell lies over whatever the ground is.
        if (_cover.GetDepth(world, tile) >= WGSnowCover.CoverFrom)
            return _proto.TryIndex(Snow, out ground);

        var id = _tiles[tileRef.Tile.TypeId].ID;
        foreach (var kind in _proto.EnumeratePrototypes<WGDustGroundPrototype>())
        {
            if (!kind.Tiles.Contains(id))
                continue;

            ground = kind;
            return true;
        }

        return false;
    }

    /// <summary>Takes the wet out of the fur, so it stops losing heat to it. How well the fur keeps warmth is untouched.</summary>
    private void Dry(EntityUid uid)
    {
        if (!TryComp<WGWarmthComponent>(uid, out var warmth) || warmth.Wetness <= 0f)
            return;

        warmth.Wetness = 0f;
        if (HasComp<ActorComponent>(uid))
            Dirty(uid, warmth);
    }

    /// <summary>Cools a body that is over its normal temperature, never under it, so this is no way to grow cold.</summary>
    private void Cool(Entity<WGDustBathComponent> ent)
    {
        if (!TryComp<TemperatureComponent>(ent, out var temperature)
            || !TryComp<ThermalRegulatorComponent>(ent, out var regulator))
            return;

        var skin = temperature.CurrentTemperature;
        if (skin > regulator.NormalBodyTemperature)
        {
            _temperature.ForceChangeTemperature(ent,
                MathF.Max(regulator.NormalBodyTemperature, skin - ent.Comp.SkinCooling), temperature);
        }

        _core.CoolCore(ent, (float) ent.Comp.Delay.TotalSeconds, ent.Comp.CoreCoolSeconds);
    }

    /// <summary>Presses fallen snow down, or scuffs the ground where none lies. A body's last scuff goes when it makes another.</summary>
    private void LeaveMark(Entity<WGDustBathComponent> ent, Entity<MapGridComponent> map, Vector2i tile, WGDustGroundPrototype ground)
    {
        if (ent.Comp.Mark is { } last && !TerminatingOrDeleted(last.Ground))
            _decals.RemoveDecal(last.Ground, last.Decal);

        ent.Comp.Mark = null;
        var depth = _cover.GetDepth(map, tile);
        if (depth >= WGSnowCover.CoverFrom)
        {
            _cover.SetDepth(map, tile, depth - WGSnowCover.UnitsPerLevel);
            return;
        }

        // A decal's coordinates are its corner.
        var corner = Transform(ent).Coordinates.Offset(new Vector2(-0.5f));
        if (_decals.TryAddDecal(MarkDecal, corner, out var decal, ground.Mark, cleanable: true))
            ent.Comp.Mark = (map.Owner, decal);
    }

    private void OnExamined(Entity<WGDustBathComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || _timing.CurTime >= ent.Comp.DustedUntil || !_proto.TryIndex(ent.Comp.Dusted, out var ground))
            return;

        args.PushMarkup(Loc.GetString("wg-dust-bath-examine", ("target", Identity.Entity(ent, EntityManager)),
            ("ground", Loc.GetString(ground.Name))));
    }
}