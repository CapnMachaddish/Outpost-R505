using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.ShipBody;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;

namespace Content.Client._WG.ShipBody;

/// <summary>Shows whoever is the ship where a hand lies on it: a ring that spreads once, or one that stays while the hand does.</summary>
public sealed class WGShipTouchOverlay : Overlay
{
    // Over the static of an AI's view: a ship feels where it can't see.
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    private const float Least = 0.25f;
    private const float Most = 0.9f;

    private readonly IConfigurationManager _cfg;
    private readonly IEntityManager _entMan;
    private readonly SharedTransformSystem _transform;
    private readonly WGShipBodyClientSystem _body;

    public WGShipTouchOverlay(IEntityManager entMan, WGShipBodyClientSystem body)
    {
        _cfg = IoCManager.Resolve<IConfigurationManager>();
        _entMan = entMan;
        _transform = entMan.System<SharedTransformSystem>();
        _body = body;
        ZIndex = 20;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args) => _body.Marks.Count > 0;

    protected override void Draw(in OverlayDrawArgs args)
    {
        var still = _cfg.GetCVar(CCVars.ReducedMotion);
        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle)).Accent;
        foreach (var mark in _body.Marks)
        {
            if (_entMan.Deleted(mark.Ship) || _entMan.GetComponent<TransformComponent>(mark.Ship).MapID != args.MapId)
                continue;

            var at = Vector2.Transform(mark.Place, _transform.GetWorldMatrix(mark.Ship));
            var stays = mark.Touch is WGShipTouch.Hold or WGShipTouch.Lean;
            var color = mark.Touch switch
            {
                WGShipTouch.Slap => Color.White,
                WGShipTouch.Shush => Color.Gray,
                _ => skin,
            };

            // One that stays beats slowly, like a heart.
            var spread = still ? 0.5f : stays ? 0.4f + 0.1f * MathF.Sin(mark.Age * MathF.Tau * 0.8f) : MathF.Min(1f, mark.Age / 0.8f);
            var alpha = stays ? 0.8f : Math.Clamp((mark.Length - mark.Age) / mark.Length, 0f, 1f);
            var radius = MathHelper.Lerp(Least, Most, spread);
            args.WorldHandle.DrawCircle(at, radius, color.WithAlpha(0.18f * alpha));
            args.WorldHandle.DrawCircle(at, radius, color.WithAlpha(alpha), false);
        }
    }
}
