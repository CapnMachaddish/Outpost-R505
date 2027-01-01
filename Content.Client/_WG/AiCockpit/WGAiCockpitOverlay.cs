using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared._WG.AiCoreCell;
using Content.Shared._WG.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._WG.AiCockpit;

/// <summary>Writes why a click was refused above what was clicked, and draws the line Find's view flew along.</summary>
public sealed partial class WGAiCockpitOverlay : Overlay
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    /// <summary>How far above a thing's middle the words are, in tiles.</summary>
    private const float Height = 0.6f;

    private readonly WGAiAnswerSystem _answers;
    private readonly SharedTransformSystem _transform;
    private readonly Font _font;

    public override OverlaySpace Space => OverlaySpace.WorldSpace | OverlaySpace.ScreenSpace;

    public WGAiCockpitOverlay(WGAiAnswerSystem answers)
    {
        IoCManager.InjectDependencies(this);
        _answers = answers;
        _transform = _entities.System<SharedTransformSystem>();
        _font = _resources.NotoStack(variation: "Bold", size: 11);
        ZIndex = 20;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (_entities.HasComponent<WGAiAsleepComponent>(_player.LocalEntity))
            return false;

        return args.Space == OverlaySpace.WorldSpace ? _answers.Trail != null : _answers.Refusals.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        if (args.Space == OverlaySpace.WorldSpace)
            DrawTrail(args, skin);
        else
            DrawRefusals(args, skin);
    }

    private void DrawTrail(in OverlayDrawArgs args, WolfgateSkin skin)
    {
        if (_answers.Trail is not { } trail || !_entities.TryGetComponent(trail.Ship, out TransformComponent? xform) || xform.MapID != args.MapId)
            return;

        var age = (float) ((_timing.RealTime - trail.At).TotalSeconds / WGAiAnswerSystem.TrailLife.TotalSeconds);
        if (age >= 1f)
            return;

        // Its tail follows the view and has caught up by the end.
        var handle = args.WorldHandle;
        var color = skin.Accent.WithAlpha(1f - age);
        handle.SetTransform(_transform.GetWorldMatrix(trail.Ship));
        handle.DrawLine(Vector2.Lerp(trail.From, trail.To, age), trail.To, color);
        handle.DrawCircle(trail.To, 0.4f + age * 0.6f, color, false);
        handle.SetTransform(Matrix3x2.Identity);
    }

    private void DrawRefusals(in OverlayDrawArgs args, WolfgateSkin skin)
    {
        var scale = _ui.RootControl.UIScale;
        foreach (var (target, (reason, at)) in _answers.Refusals)
        {
            var age = (float) ((_timing.RealTime - at).TotalSeconds / WGAiAnswerSystem.RefusalLife.TotalSeconds);
            if (age >= 1f || !_entities.TryGetComponent(target, out TransformComponent? xform) || xform.MapID != args.MapId)
                continue;

            var middle = _eye.WorldToScreen(_transform.GetWorldPosition(xform));
            var tile = (_eye.WorldToScreen(_transform.GetWorldPosition(xform) + Vector2.UnitX) - middle).Length();
            var text = Loc.GetString($"wg-ai-refusal-{reason.ToString().ToLowerInvariant()}");
            var size = args.ScreenHandle.GetDimensions(_font, text, scale);
            var place = (middle - new Vector2(size.X / 2f, tile * Height + size.Y)).Rounded();
            var alpha = Math.Clamp((1f - age) * 3f, 0f, 1f);
            args.ScreenHandle.DrawString(_font, place + Vector2.One, text, scale, Color.Black.WithAlpha(alpha));
            args.ScreenHandle.DrawString(_font, place, text, scale, skin.Caution.WithAlpha(alpha));
        }
    }
}
