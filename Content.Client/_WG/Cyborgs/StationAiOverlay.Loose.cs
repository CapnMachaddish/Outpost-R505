using Content.Shared.Silicons.StationAi;

namespace Content.Client.Silicons.StationAi;

public sealed partial class StationAiOverlay
{
    /// <summary>Whether the player's core is unbolted or has no eye, so none of a ship's cameras are drawn.</summary>
    public bool WgFromCore => _player.LocalEntity is { } ai && _entManager.System<SharedStationAiSystem>().WGLooksFromCore(ai);

    /// <summary>The circle left clear of static when no camera is drawn: what is near the player, on any map and on or off a grid.</summary>
    public Circle? WgNearSight => _player.LocalEntity is { } ai && _entManager.TryGetComponent(ai, out TransformComponent? xform)
        ? new Circle(_entManager.System<SharedTransformSystem>().GetWorldPosition(xform), SharedStationAiSystem.WGNearSight)
        : null;
}
