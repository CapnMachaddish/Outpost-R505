using System.Numerics;
using Content.Client.Construction;
using Content.Client.ContextMenu.UI;
using Content.Client.Gameplay;
using Content.Client.Interaction;
using Content.Client.Storage.Components;
using Content.Client.UserInterface.Systems.Actions;
using Content.Shared.Disposal.Components;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Placeable;
using Content.Shared.Storage;
using Robust.Client.Input;
using Robust.Client.State;
using Robust.Shared.Input;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._WG.TidyMagnet;

/// <summary>What the pointer is on while staff pick a place, and whether it would do.</summary>
public readonly record struct WGTidyPick(bool Fits, string Text, EntityUid? Target, EntityCoordinates Spot, Vector2i? Tile);

/// <summary>
/// Picking a tidy magnet's drop-off or disposal unit with a click in the world. A right click or Escape calls it off. The
/// checks here only guide the pointer; the server makes its own.
/// </summary>
public sealed partial class WGTidyMagnetPickSystem : EntitySystem
{
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private Action<WGTidyPick>? _picked;
    private float _range;

    /// <summary>The magnet a place is being picked for.</summary>
    public EntityUid? Magnet { get; private set; }

    /// <summary>Whether a disposal unit is being picked, and not the drop-off.</summary>
    public bool Overflow { get; private set; }

    /// <summary>Raised when picking starts or ends.</summary>
    public event Action? Changed;

    public override void Initialize()
    {
        base.Initialize();
        CommandBinds.Builder
            .BindBefore(EngineKeyFunctions.Use, new PointerInputCmdHandler(OnUse, outsidePrediction: true),
                typeof(ActionUIController), typeof(ConstructionSystem), typeof(DragDropSystem), typeof(SharedInteractionSystem))
            .BindBefore(EngineKeyFunctions.UseSecondary, new PointerInputCmdHandler(OnSecondary, outsidePrediction: true),
                typeof(EntityMenuUIController))
            .Register<WGTidyMagnetPickSystem>();
        _input.FirstChanceOnKeyEvent += OnKey;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CommandBinds.Unregister<WGTidyMagnetPickSystem>();
        _input.FirstChanceOnKeyEvent -= OnKey;
        _picked = null;
        Magnet = null;
    }

    /// <summary>Starts picking. The callback gets the first click that fits.</summary>
    public void Start(EntityUid magnet, bool overflow, float range, Action<WGTidyPick> picked)
    {
        Magnet = magnet;
        Overflow = overflow;
        _range = range;
        _picked = picked;
        Changed?.Invoke();
    }

    /// <summary>Calls picking off, if it is for this magnet.</summary>
    public void Stop(EntityUid magnet)
    {
        if (Magnet != magnet)
            return;

        Magnet = null;
        _picked = null;
        Changed?.Invoke();
    }

    private bool OnUse(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (Magnet is not { } magnet)
            return false;

        // A click that doesn't fit does nothing: the pointer already says why.
        if (!args.Coordinates.IsValid(EntityManager) || Look(_transform.ToMapCoordinates(args.Coordinates)) is not { Fits: true } pick)
            return true;

        var picked = _picked;
        Stop(magnet);
        picked?.Invoke(pick);
        return true;
    }

    private bool OnSecondary(in PointerInputCmdHandler.PointerInputCmdArgs args)
    {
        if (Magnet is not { } magnet)
            return false;

        Stop(magnet);
        return true;
    }

    private void OnKey(KeyEventArgs args, KeyEventType type)
    {
        if (Magnet is not { } magnet || args.Handled || type != KeyEventType.Down || args.Key != Keyboard.Key.Escape)
            return;

        args.Handle();
        Stop(magnet);
    }

    /// <summary>Finds what a place in the world would link: the topmost thing that fits, else the floor tile there.</summary>
    public WGTidyPick Look(MapCoordinates place)
    {
        if (Magnet is not { } magnet || !TryComp(magnet, out TransformComponent? xform))
            return Refuse("wg-tidy-magnet-link-other-grid");

        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return Refuse("wg-tidy-magnet-link-far");

        if (!_map.TryFindGridAt(place, out var under, out _) || under != gridUid)
            return Refuse("wg-tidy-magnet-link-other-grid");

        var local = _map.WorldToLocal(gridUid, grid, place.Position);
        var spot = new EntityCoordinates(gridUid, local);
        var tile = _map.LocalToTile(gridUid, grid, spot);
        var unit = false;
        if (_state.CurrentState is GameplayStateBase gameplay)
        {
            foreach (var uid in gameplay.GetClickableEntities(place))
            {
                if (Transform(uid).ParentUid != gridUid)
                    continue;

                var isUnit = HasComp<DisposalUnitComponent>(uid);
                unit |= isUnit;
                if (Overflow ? !isUnit : isUnit || !Holds(uid))
                    continue;

                var at = Transform(uid).LocalPosition;
                var stands = _map.LocalToTile(gridUid, grid, new EntityCoordinates(gridUid, at));
                return InRange(at, xform)
                    ? new WGTidyPick(true, Name(uid), uid, spot, stands)
                    : Refuse("wg-tidy-magnet-link-far", stands);
            }
        }

        if (Overflow)
            return Refuse("wg-tidy-magnet-link-no-unit", tile);
        if (unit)
            return Refuse("wg-tidy-magnet-link-no-fit", tile);
        if (!InRange(local, xform))
            return Refuse("wg-tidy-magnet-link-far", tile);
        if (!_map.TryGetTileRef(gridUid, grid, tile, out var floor) || floor.Tile.IsEmpty ||
            _turf.IsTileBlocked(floor, CollisionGroup.Impassable))
            return Refuse("wg-tidy-magnet-link-no-floor", tile);

        return new WGTidyPick(true, Loc.GetString("wg-tidy-magnet-pick-floor"), null, spot, tile);
    }

    private bool Holds(EntityUid uid)
    {
        return HasComp<EntityStorageComponent>(uid) || HasComp<StorageComponent>(uid) || HasComp<PlaceableSurfaceComponent>(uid);
    }

    private bool InRange(Vector2 local, TransformComponent magnet)
    {
        return (local - magnet.LocalPosition).Length() <= _range;
    }

    private WGTidyPick Refuse(string reason, Vector2i? tile = null)
    {
        return new WGTidyPick(false, Loc.GetString(reason, ("range", (int) _range)), null, EntityCoordinates.Invalid, tile);
    }
}
