using System.Numerics;
using Content.Shared._WG.RaceMoth;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceMoth;

/// <summary>
/// Draws the lights a moth felt as soft glows over everything, walls and darkness included. A far one is a faint glow
/// toward the edge of the view, on the side it lies.
/// </summary>
public sealed class WGLampGlowOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private static readonly Color Glow = Color.FromHex("#FFD08A");

    /// <summary>Radius in tiles and opacity of the discs that add up to one glow.</summary>
    private static readonly (float Radius, float Alpha)[] Discs = { (1f, 0.05f), (0.7f, 0.08f), (0.42f, 0.14f), (0.18f, 0.35f) };

    private const float FarScale = 1.3f;
    private const float FarAlpha = 0.55f;

    /// <summary>How far toward the nearest edge of the view a far light is drawn.</summary>
    private const float EdgeShare = 0.88f;

    private const float FadeIn = 0.6f;
    private const float FadeOut = 2f;

    private readonly IEntityManager _entMan;
    private readonly IGameTiming _timing;
    private readonly IPlayerManager _player;
    private readonly SharedTransformSystem _transform;
    private readonly WGLampGlowSystem _glows;

    public WGLampGlowOverlay(IEntityManager entMan, IPlayerManager player, IGameTiming timing, WGLampGlowSystem glows)
    {
        _entMan = entMan;
        _player = player;
        _timing = timing;
        _glows = glows;
        _transform = entMan.System<SharedTransformSystem>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _glows.Current != null;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_glows.Current is not { } glows
            || _player.LocalEntity is not { } player
            || !_entMan.TryGetComponent(player, out TransformComponent? xform) || xform.MapID != args.MapId
            || !_entMan.TryGetEntity(glows.Ground, out var ground)
            || !_entMan.TryGetComponent(ground, out TransformComponent? groundXform) || groundXform.MapID != args.MapId
            || !_entMan.TryGetComponent(ground, out MapGridComponent? grid))
            return;

        var age = (float) (_timing.RealTime - _glows.Start).TotalSeconds;
        var left = (float) glows.Duration.TotalSeconds - age;
        var strength = Math.Clamp(MathF.Min(age / FadeIn, left / FadeOut), 0f, 1f);
        if (strength <= 0f)
            return;

        var handle = args.WorldHandle;
        var (_, rotation, matrix) = _transform.GetWorldPositionRotationMatrix(groundXform);
        foreach (var tile in glows.Near)
        {
            var center = ((Vector2) tile + new Vector2(0.5f)) * grid.TileSize;
            DrawGlow(handle, Vector2.Transform(center, matrix), 1f, strength);
        }

        var here = _transform.GetWorldPosition(xform);
        var view = args.WorldBounds.Box;
        var edge = MathF.Min(view.Width, view.Height) / 2f * EdgeShare;
        foreach (var far in glows.Far)
        {
            var direction = (WGLampGlowsEvent.DirectionOf(far) + rotation).ToVec();
            DrawGlow(handle, here + direction * edge, FarScale, strength * FarAlpha);
        }
    }

    private static void DrawGlow(DrawingHandleWorld handle, Vector2 center, float scale, float strength)
    {
        foreach (var (radius, alpha) in Discs)
        {
            handle.DrawCircle(center, radius * scale, Glow.WithAlpha(alpha * strength));
        }
    }
}
