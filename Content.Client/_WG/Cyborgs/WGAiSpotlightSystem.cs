using Content.Shared.Light.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Map;

namespace Content.Client._WG.Cyborgs;

/// <summary>
/// While an AI has its camera lights on, lights the spot under its cursor. The light exists on the AI's own client only,
/// so nothing is sent for it and nobody else sees it.
/// </summary>
public sealed partial class WGAiSpotlightSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float Radius = 5f;
    private const float Energy = 1.5f;

    private EntityUid? _spot;

    /// <summary>The light under the cursor while it is up. Photos leave it out.</summary>
    public EntityUid? Spot => _spot;

    public override void Shutdown()
    {
        base.Shutdown();
        Remove();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!LightsOn())
        {
            Remove();
            return;
        }

        var cursor = _eye.PixelToMap(_input.MouseScreenPosition);
        if (cursor.MapId == MapId.Nullspace)
        {
            Remove();
            return;
        }

        if (_spot is not { } spot || TerminatingOrDeleted(spot))
        {
            spot = Spawn(null, cursor);
            var light = EnsureComp<PointLightComponent>(spot);
            _light.SetCastShadows(spot, false, light);
            _light.SetRadius(spot, Radius, light);
            _light.SetEnergy(spot, Energy, light);
            _spot = spot;
        }

        _transform.SetMapCoordinates(spot, cursor);
    }

    /// <summary>Whether the local player is an AI looking through its own eye with the camera lights on.</summary>
    private bool LightsOn()
    {
        return _player.LocalEntity is { } ai
            && HasComp<StationAiHeldComponent>(ai)
            && TryComp<EyeComponent>(ai, out var eye)
            && HasComp<LightOnCollideColliderComponent>(eye.Target);
    }

    private void Remove()
    {
        if (_spot is { } spot && !TerminatingOrDeleted(spot))
        {
            // Off at once: it is drawn until the next tick deletes it, and a photo could be taken before that.
            _light.SetEnabled(spot, false);
            QueueDel(spot);
        }

        _spot = null;
    }
}
