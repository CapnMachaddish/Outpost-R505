using Content.Server.Sandbox;
using Robust.Server.Console;
using Robust.Shared.Placement;
using Robust.Shared.Player;
using EnginePlacementSystem = Robust.Server.Placement.PlacementSystem;

namespace Content.Server._WG.MappingMode;

/// <summary>
/// Checks each engine placement request before the engine handles it. The engine's attempt event names only the
/// player and the kind of request, so a mapper's request is checked here: refused coordinates are taken out, tiles off
/// every grid are routed, and the verdict waits for the attempt event the engine raises next.
/// </summary>
public sealed partial class WGMappingModeSystem
{
    [Dependency] private IConGroupController _conGroup = default!;

    /// <summary>The mapper request checked last, if it may go ahead; the engine's attempt event for it claims it.</summary>
    private (ICommonSession Session, PlacementRequestType Type)? _allowedRequest;

    private void InitializePlacement()
    {
        SubscribeNetworkEvent<RequestPlaceEntitiesEvent>(OnPlaceEntitiesRequest, before: [typeof(EnginePlacementSystem)]);
        SubscribeNetworkEvent<RequestPlaceTilesEvent>(OnPlaceTilesRequest, before: [typeof(EnginePlacementSystem)]);
        SubscribeNetworkEvent<RequestEraseEntityEvent>(OnEraseEntityRequest, before: [typeof(EnginePlacementSystem)]);
        SubscribeNetworkEvent<RequestEraseRectEvent>(OnEraseRectRequest, before: [typeof(EnginePlacementSystem)]);
    }

    /// <summary>
    /// The sandbox's placement check: whether the mapper request the engine is about to handle passed the gate.
    /// Admins and an open sandbox are let through before this.
    /// </summary>
    public bool AllowPlacement(ICommonSession player, PlacementRequestType type)
    {
        if (_allowedRequest is not { } allowed || allowed.Session != player || allowed.Type != type)
            return false;

        _allowedRequest = null;
        return true;
    }

    /// <summary>Whether a player's placement skips the mapper gate: the sandbox is open or they place as an admin.</summary>
    private bool PlacesFreely(ICommonSession player, out bool admin)
    {
        admin = false;
        if (EntityManager.System<SandboxSystem>().IsSandboxEnabled)
            return true;

        admin = _conGroup.CanAdminPlace(player);
        return admin;
    }

    private void OnPlaceEntitiesRequest(RequestPlaceEntitiesEvent ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        _allowedRequest = null;

        if (PlacesFreely(player, out var admin))
        {
            // Admins who map get the won't-be-saved warning too.
            if (admin && Enabled)
                WarnUnsaved(player, ev.Prototype);

            return;
        }

        if (AllowPlacement(player, ev))
            _allowedRequest = (player, PlacementRequestType.PlaceEntities);
    }

    private void OnPlaceTilesRequest(RequestPlaceTilesEvent ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        _allowedRequest = null;

        if (PlacesFreely(player, out var admin))
        {
            if (admin)
                RouteAdminPlacement(player, ev);

            return;
        }

        if (AllowPlacement(player, ev))
            _allowedRequest = (player, PlacementRequestType.PlaceTiles);
    }

    private void OnEraseEntityRequest(RequestEraseEntityEvent ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        _allowedRequest = null;

        if (!PlacesFreely(player, out _) && AllowPlacement(player, ev))
            _allowedRequest = (player, PlacementRequestType.EraseEntity);
    }

    private void OnEraseRectRequest(RequestEraseRectEvent ev, EntitySessionEventArgs args)
    {
        var player = args.SenderSession;
        _allowedRequest = null;

        if (!PlacesFreely(player, out _) && AllowPlacement(player, ev))
            _allowedRequest = (player, PlacementRequestType.EraseRect);
    }
}
