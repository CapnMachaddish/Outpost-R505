using System.Numerics;
using Content.Client._WG.GhostHide;
using Content.Shared.CCVar;
using Content.Shared.Examine;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.QuickSignals;

/// <summary>
/// Pops a signal's icon up over its sender's head: it springs in, drifts up and fades, on a dark disc so it reads on any
/// floor. Only those who received the signal see it.
/// </summary>
public sealed class WGQuickSignalHeadOverlay : Overlay
{
    // Above lighting, like the speech bubbles, so it reads in the dark.
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    /// <summary>How long an icon stays up.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(2.2);

    private const float PopTime = 0.3f;
    private const float FadeTime = 0.5f;

    /// <summary>The icon's size, and its height over the body at first and at the end, in tiles.</summary>
    private const float Size = 0.55f;
    private const float Rise = 0.3f;
    private const float Height = 0.95f;

    private readonly IEntityManager _entMan;
    private readonly IPlayerManager _player;
    private readonly IGameTiming _timing;
    private readonly IConfigurationManager _cfg;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;
    private readonly ExamineSystemShared _examine;
    private readonly SharedContainerSystem _container;
    private readonly WGQuickSignalClientSystem _signals;
    private readonly WGGhostHideSystem _hides;

    public WGQuickSignalHeadOverlay(IEntityManager entMan)
    {
        _entMan = entMan;
        _player = IoCManager.Resolve<IPlayerManager>();
        _timing = IoCManager.Resolve<IGameTiming>();
        _cfg = IoCManager.Resolve<IConfigurationManager>();
        _sprite = entMan.System<SpriteSystem>();
        _transform = entMan.System<SharedTransformSystem>();
        _examine = entMan.System<ExamineSystemShared>();
        _container = entMan.System<SharedContainerSystem>();
        _signals = entMan.System<WGQuickSignalClientSystem>();
        _hides = entMan.System<WGGhostHideSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_signals.Heads.Count == 0)
            return;

        var eye = args.Viewport.Eye;
        var screenRot = -(eye?.Rotation ?? Angle.Zero);
        var viewer = _player.LocalEntity;
        var still = _cfg.GetCVar(CCVars.ReducedMotion);

        foreach (var (body, (signal, start)) in _signals.Heads)
        {
            if (signal.Icon is not { } icon ||
                !_entMan.TryGetComponent(body, out TransformComponent? xform) || xform.MapID != args.MapId)
                continue;

            if (eye is { DrawFov: true } && viewer != null && viewer != body
                && !_examine.InRangeUnOccluded(viewer.Value, body, ExamineSystemShared.MaxRaycastRange))
                continue;

            if (viewer != body && Hidden(body) || _hides.Hides(body))
                continue;

            var age = (float) (_timing.CurTime - start).TotalSeconds;
            var left = (float) Duration.TotalSeconds - age;
            if (left <= 0f)
                continue;

            var alpha = Math.Clamp(MathF.Min(age / (PopTime / 2f), left / FadeTime), 0f, 1f);
            var scale = still ? 1f : BackOut(Math.Clamp(age / PopTime, 0f, 1f));
            var rise = still ? 0f : Rise * EaseOut(Math.Clamp(age / (float) Duration.TotalSeconds, 0f, 1f));

            var center = _transform.GetWorldPosition(xform) + screenRot.RotateVec(new Vector2(0f, Height + rise));
            if (!args.WorldAABB.Enlarged(1f).Contains(center))
                continue;

            var size = Size * scale;
            args.WorldHandle.DrawCircle(center, size * 0.62f, Color.Black.WithAlpha(0.6f * alpha));
            args.WorldHandle.DrawTextureRect(_sprite.Frame0(icon),
                new Box2Rotated(Box2.CenteredAround(center, new Vector2(size * 0.8f)), screenRot, center),
                signal.Color.WithAlpha(alpha));
        }
    }

    /// <summary>
    /// Whether the body is shut in something that hides it, as a locker or a body bag does; the line of sight check
    /// passes through what holds it. A container that shows its contents hides nothing.
    /// </summary>
    private bool Hidden(EntityUid body)
    {
        var uid = body;
        for (var depth = 0; depth < 8 && _container.TryGetContainingContainer((uid, null, null), out var container); depth++)
        {
            if (!container.ShowContents)
                return true;

            uid = container.Owner;
        }

        return false;
    }

    /// <summary>Grows past full size and settles back, for the pop.</summary>
    private static float BackOut(float t)
    {
        const float s = 1.7f;
        var u = t - 1f;
        return 1f + (s + 1f) * u * u * u + s * u * u;
    }

    private static float EaseOut(float t)
    {
        return 1f - (1f - t) * (1f - t);
    }
}
