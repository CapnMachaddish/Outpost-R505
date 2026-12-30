using System.Numerics;
using Content.Client._WG.Shuttles.UI;
using Content.Client._WG.Wolfmed.Overlays;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;

namespace Content.Client._WG.Carcinoma;

/// <summary>Draw the Avatar's remaining health and the two attack phase thresholds.</summary>
public sealed partial class WGAvatarHealthOverlay : Overlay
{
    [Dependency] private IResourceCache _cache = default!;
    [Dependency] private IEyeManager _eye = default!;

    private static readonly Color Backing = Color.FromHex("#190E17ED");
    private static readonly Color Empty = Color.FromHex("#54303C");
    private static readonly Color Blood = Color.FromHex("#E04553");
    private static readonly Color Gold = Color.FromHex("#FFD481");
    private readonly WGAvatarFightSystem _fight;
    private readonly Font _font;

    /// <inheritdoc/>
    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    /// <summary>Use the main viewport only, so consoles cannot duplicate the bar.</summary>
    public WGAvatarHealthOverlay(WGAvatarFightSystem fight)
    {
        IoCManager.InjectDependencies(this);
        _fight = fight;
        _font = new VectorFont(_cache.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 13);
    }

    /// <inheritdoc/>
    protected override bool BeforeDraw(in OverlayDrawArgs args) =>
        _fight.Health != null && ShuttleHullRoofOverlay.IsPilotPass(args.Viewport.Eye, _eye.CurrentEye, primaryOnly: true);

    /// <inheritdoc/>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_fight.Health is not { } health)
            return;

        var screen = WolfmedSyntheticHudLayout.Screen(in args);
        var scale = MathF.Min((args.ViewportControl as Control)?.UIScale ?? 1f, screen.Width / 680f);
        if (scale <= 0)
            return;

        var handle = args.ScreenHandle;
        var width = 380f * scale;
        var left = screen.Center.X - width / 2f;
        var right = left + width;
        var top = screen.Top + 48f * scale;
        var bar = top + 25f * scale;
        var bottom = bar + 8f * scale;
        var pad = 8f * scale;
        handle.DrawRect(new UIBox2(left - pad, top, right + pad, bottom + pad), Backing);
        handle.DrawRect(new UIBox2(left, bar, right, bottom), Empty);
        handle.DrawRect(new UIBox2(left, bar, left + width * health, bottom), Blood);

        var first = left + width * 0.65f;
        var second = left + width * 0.30f;
        handle.DrawRect(new UIBox2(first - scale, bar, first + scale, bottom), Gold);
        handle.DrawRect(new UIBox2(second - scale, bar, second + scale, bottom), Gold);

        var title = Loc.GetString("ent-WGHeartAvatar");
        var percent = Loc.GetString("wg-heart-avatar-health", ("percent", _fight.HealthPercent));
        var size = handle.GetDimensions(_font, percent, scale);
        var y = top + (bar - top - size.Y) / 2f;
        handle.DrawString(_font, new Vector2(left, y), title, scale, Color.White);
        handle.DrawString(_font, new Vector2(right - size.X, y), percent, scale, Gold);
    }
}
