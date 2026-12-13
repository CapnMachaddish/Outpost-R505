using System.Linq;
using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Decals;
using Content.Server.Light.EntitySystems;
using Content.Shared._WG.SprayPainting;
using Content.Shared._WG.SprayPainting.Components;
using Content.Shared.Database;
using Content.Shared.Decals;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.SprayPainter;
using Content.Shared.SprayPainter.Components;
using Content.Shared.Timing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.SprayPainting;

/// <summary>
/// Server side of Wolfgate's spray painting: floor decals, recolouring and coloured lights.
/// </summary>
public sealed partial class SprayPaintingSystem : EntitySystem
{
    private const float DecalRange = 0.75f;
    private static readonly Vector2 DecalOffset = new(-0.5f, -0.5f);

    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private IPrototypeManager _protos = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPointLightSystem _lights = default!;
    [Dependency] private SharedLightBulbSystem _bulbs = default!;
    [Dependency] private PoweredLightSystem _poweredLights = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UseDelaySystem _useDelay = default!;

    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<SprayPainterComponent>(SprayPainterUiKey.Key, subs =>
        {
            subs.Event<SprayPainterDecalPickedMessage>(OnDecalPicked);
            subs.Event<SprayPainterPaintColorMessage>(OnPaintColorPicked);
            subs.Event<SprayPainterRemovePaintMessage>(OnRemovePaintPicked);
            subs.Event<SprayPainterAllowDuplicateDecalsMessage>(OnAllowDuplicateDecalsPicked);
        });

        SubscribeLocalEvent<SprayPainterComponent, AfterInteractEvent>(OnPainterAfterInteract);
        SubscribeLocalEvent<SprayPainterComponent, SprayPaintingDoAfterEvent>(OnPaintDoAfter);
        SubscribeLocalEvent<SprayPaintableComponent, InteractUsingEvent>(OnPaintableInteract);
        SubscribeLocalEvent<SprayPaintableComponent, MapInitEvent>(OnPaintableMapInit);
        SubscribeLocalEvent<SprayPaintableComponent, EntInsertedIntoContainerMessage>(OnPaintableBulbInserted);
    }

    #region UI

    private void OnDecalPicked(Entity<SprayPainterComponent> ent, ref SprayPainterDecalPickedMessage args)
    {
        if (!TryComp<SprayPainterExpansionComponent>(ent, out var expansion))
            return;

        if (args.Id != null && !_protos.HasIndex<DecalPrototype>(args.Id))
            return;

        expansion.PickedDecal = args.Id;
        Dirty(ent, expansion);
    }

    private void OnPaintColorPicked(Entity<SprayPainterComponent> ent, ref SprayPainterPaintColorMessage args)
    {
        if (!TryComp<SprayPainterExpansionComponent>(ent, out var expansion))
            return;

        expansion.PaintColor = args.Color.WithAlpha(1f);
        Dirty(ent, expansion);
    }

    private void OnRemovePaintPicked(Entity<SprayPainterComponent> ent, ref SprayPainterRemovePaintMessage args)
    {
        if (!TryComp<SprayPainterExpansionComponent>(ent, out var expansion))
            return;

        expansion.RemovePaint = args.Remove;
        Dirty(ent, expansion);
    }

    private void OnAllowDuplicateDecalsPicked(Entity<SprayPainterComponent> ent, ref SprayPainterAllowDuplicateDecalsMessage args)
    {
        if (!TryComp<SprayPainterExpansionComponent>(ent, out var expansion))
            return;

        expansion.AllowDuplicateDecals = args.Allow;
        Dirty(ent, expansion);
    }

    #endregion

    #region Decals

    private void OnPainterAfterInteract(Entity<SprayPainterComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        if (!TryComp<SprayPainterExpansionComponent>(ent, out var expansion))
            return;

        if (TryComp<UseDelayComponent>(ent, out var delay) && !_useDelay.TryResetDelay((ent, delay), checkDelayed: true))
            return;

        if (expansion.RemovePaint)
        {
            args.Handled = TryRemoveDecals(ent, args);
            return;
        }

        if (expansion.PickedDecal is not { } decalId)
            return;

        if (!_protos.TryIndex(decalId, out DecalPrototype? decalProto))
            return;

        args.Handled = TryPaintDecal(ent, expansion, decalProto, args);
    }

    private bool TryPaintDecal(
        Entity<SprayPainterComponent> painter,
        SprayPainterExpansionComponent expansion,
        DecalPrototype decalProto,
        AfterInteractEvent args)
    {
        if (!TryGetDecalCoordinates(args.ClickLocation, out var decalCoordinates, out var tileCenter))
            return false;

        var grid = _transform.GetGrid(decalCoordinates);
        if (grid is not { } gridUid)
        {
            _popup.PopupClient(Loc.GetString("spray-painter-decal-invalid-location"), args.User, args.User);
            return true;
        }

        var existing = _decals.GetDecalsInRange(gridUid, tileCenter, DecalRange);
        var sameId = existing
            .Where(x => x.Decal.Cleanable && x.Decal.Id == decalProto.ID)
            .ToArray();

        // Capacity is checked after replacing our own copy, and before anything is removed.
        var replaced = expansion.AllowDuplicateDecals ? 0 : sameId.Length;
        if (existing.Count - replaced >= expansion.MaxDecalsPerTile)
        {
            _popup.PopupClient(Loc.GetString("spray-painter-decal-tile-full"), args.User, args.User);
            return true;
        }

        var color = decalProto.DefaultCustomColor ? expansion.PaintColor : (Color?) null;

        // Decal sprites already carry their own direction, same as the sandbox decal placer.
        if (!_decals.TryAddDecal(
                decalProto.ID,
                decalCoordinates,
                out _,
                color: color,
                rotation: Angle.Zero,
                zIndex: 0,
                cleanable: true))
        {
            _popup.PopupClient(Loc.GetString("spray-painter-decal-invalid-location"), args.User, args.User);
            return true;
        }

        // Only drop the old copy once the replacement was added, so a failed repaint keeps the existing decal.
        if (!expansion.AllowDuplicateDecals)
        {
            foreach (var (decalId, _) in sameId)
                _decals.RemoveDecal(gridUid, decalId);
        }

        _audio.PlayPvs(painter.Comp.SpraySound, painter);
        _adminLogger.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.User):user} painted decal {decalProto.ID} at {decalCoordinates:targetlocation}");
        return true;
    }

    private bool TryRemoveDecals(Entity<SprayPainterComponent> painter, AfterInteractEvent args)
    {
        if (!TryGetDecalCoordinates(args.ClickLocation, out var coordinates, out var tileCenter))
            return false;

        var grid = _transform.GetGrid(coordinates);
        if (grid is not { } gridUid)
            return false;

        var removed = 0;
        foreach (var (decalId, decal) in _decals.GetDecalsInRange(gridUid, tileCenter, DecalRange))
        {
            // Painted decals are cleanable; permanent map markings are not.
            if (!decal.Cleanable)
                continue;

            if (_decals.RemoveDecal(gridUid, decalId))
                removed++;
        }

        if (removed == 0)
        {
            _popup.PopupClient(Loc.GetString("spray-painter-decal-none-here"), args.User, args.User);
            return true;
        }

        _audio.PlayPvs(painter.Comp.SpraySound, painter);
        _adminLogger.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.User):user} removed {removed} decal(s) at {coordinates:targetlocation}");
        return true;
    }

    /// <summary>
    /// Turns a click into the tile's lower-left decal coordinate and its centre for range lookups.
    /// </summary>
    private bool TryGetDecalCoordinates(EntityCoordinates click, out EntityCoordinates decalCoordinates, out Vector2 tileCenter)
    {
        decalCoordinates = default;
        tileCenter = default;

        if (!click.IsValid(EntityManager))
            return false;

        var position = click.Position;
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y))
            return false;

        tileCenter = new Vector2(MathF.Floor(position.X) + 0.5f, MathF.Floor(position.Y) + 0.5f);
        decalCoordinates = click.WithPosition(tileCenter + DecalOffset);
        return true;
    }

    #endregion

    #region Recolouring

    private void OnPaintableInteract(Entity<SprayPaintableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!TryComp<SprayPainterComponent>(args.Used, out var painter) ||
            !TryComp<SprayPainterExpansionComponent>(args.Used, out var expansion))
        {
            return;
        }

        var color = expansion.PaintColor;
        var clear = expansion.RemovePaint;

        if (clear && ent.Comp.PaintedColor == null)
        {
            _popup.PopupClient(Loc.GetString("spray-painter-nothing-to-remove"), args.User, args.User);
            args.Handled = true;
            return;
        }

        // A fixture whose bulb is missing has nothing to paint into.
        if (!clear && ent.Comp.PaintLight && !ent.Comp.PaintSprite)
        {
            if (!_lights.TryGetLight(ent, out _) &&
                (!TryComp<PoweredLightComponent>(ent, out var light) || _poweredLights.GetBulb(ent, light) == null))
            {
                _popup.PopupClient(Loc.GetString("spray-painter-no-light"), args.User, args.User);
                args.Handled = true;
                return;
            }
        }

        var doAfter = new DoAfterArgs(
            EntityManager,
            args.User,
            painter.PipeSprayTime,
            new SprayPaintingDoAfterEvent(color, clear),
            args.Used,
            target: ent,
            used: args.Used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DuplicateCondition = DuplicateConditions.SameTarget,
            NeedHand = true,
        };

        args.Handled = _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnPaintDoAfter(Entity<SprayPainterComponent> ent, ref SprayPaintingDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        if (args.Args.Target is not { } target || !TryComp<SprayPaintableComponent>(target, out var paintable))
            return;

        if (args.Args.Used is not { } used || used != ent.Owner)
            return;

        if (args.Clear)
        {
            if (paintable.PaintedColor == null)
            {
                args.Handled = true;
                return;
            }

            ClearPaint(target, paintable);
            _audio.PlayPvs(ent.Comp.SpraySound, target);
            _adminLogger.Add(LogType.Action, LogImpact.Low,
                $"{ToPrettyString(args.Args.User):user} removed the spray paint from {ToPrettyString(target):target}");
            args.Handled = true;
            return;
        }

        Paint(target, paintable, args.Color);
        _audio.PlayPvs(ent.Comp.SpraySound, target);
        _adminLogger.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(args.Args.User):user} spray painted {ToPrettyString(target):target} {args.Color:color}");
        args.Handled = true;
    }

    private void Paint(EntityUid target, SprayPaintableComponent paintable, Color color)
    {
        if (paintable.PaintedColor == null)
            CaptureOriginalColors(target, paintable);

        paintable.PaintedColor = color;
        Dirty(target, paintable);

        ApplyLightColor(target, paintable, color);
    }

    private void CaptureOriginalColors(EntityUid target, SprayPaintableComponent paintable)
    {
        if (!paintable.PaintLight)
            return;

        if (paintable.OriginalLightColor == null && _lights.TryGetLight(target, out var light))
            paintable.OriginalLightColor = light.Color;

        if (paintable.OriginalBulbColor == null &&
            TryComp<PoweredLightComponent>(target, out var powered) &&
            _poweredLights.GetBulb(target, powered) is { } bulbUid &&
            TryComp<LightBulbComponent>(bulbUid, out var bulb))
        {
            paintable.OriginalBulbColor = bulb.Color;
        }
    }

    private void ClearPaint(EntityUid target, SprayPaintableComponent paintable)
    {
        if (paintable.PaintLight)
        {
            if (_lights.TryGetLight(target, out var light))
                _lights.SetColor(target, paintable.OriginalLightColor ?? Color.White, light);

            if (TryComp<PoweredLightComponent>(target, out var powered) &&
                _poweredLights.GetBulb(target, powered) is { } bulbUid &&
                TryComp<LightBulbComponent>(bulbUid, out var bulb))
            {
                _bulbs.SetColor(bulbUid, paintable.OriginalBulbColor ?? Color.White, bulb);
            }
        }

        paintable.PaintedColor = null;
        paintable.OriginalLightColor = null;
        paintable.OriginalBulbColor = null;
        Dirty(target, paintable);
    }

    private void ApplyLightColor(EntityUid target, SprayPaintableComponent paintable, Color color)
    {
        if (!paintable.PaintLight)
            return;

        if (_lights.TryGetLight(target, out var light))
            _lights.SetColor(target, color, light);

        // Powered fixtures take their light colour from the bulb, so paint that too or a power cycle undoes it.
        if (TryComp<PoweredLightComponent>(target, out var powered) &&
            _poweredLights.GetBulb(target, powered) is { } bulbUid &&
            TryComp<LightBulbComponent>(bulbUid, out var bulb))
        {
            _bulbs.SetColor(bulbUid, color, bulb);
        }
    }

    private void OnPaintableMapInit(Entity<SprayPaintableComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.PaintedColor is not { } color)
            return;

        ApplyLightColor(ent, ent.Comp, color);
    }

    private void OnPaintableBulbInserted(Entity<SprayPaintableComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != SharedPoweredLightSystem.LightBulbContainer)
            return;

        if (ent.Comp.PaintedColor is not { } color)
            return;

        // The snapshot belongs to whichever bulb is installed now, including replacement bulbs.
        if (TryComp<LightBulbComponent>(args.Entity, out var newBulb))
            ent.Comp.OriginalBulbColor = newBulb.Color;

        // Reapply both the fixture and the new bulb so either event order leaves the light painted.
        ApplyLightColor(ent, ent.Comp, color);
    }

    #endregion
}
