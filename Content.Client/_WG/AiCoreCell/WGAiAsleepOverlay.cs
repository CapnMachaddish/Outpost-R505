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

namespace Content.Client._WG.AiCoreCell;

/// <summary>A calm, dark screen that says the core has no power. Chat and the action bar stay in front of it.</summary>
public sealed partial class WGAiAsleepOverlay : Overlay
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    /// <summary>How much of the accent is in the dark, so it can't be taken for a screen that failed.</summary>
    private const float Tint = 0.14f;

    private readonly Font _title;
    private readonly Font _text;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public WGAiAsleepOverlay()
    {
        IoCManager.InjectDependencies(this);
        _title = _resources.NotoStack(variation: "Bold", size: 20);
        _text = _resources.NotoStack(size: 12);
        ZIndex = 200;
    }

    /// <summary>Whether the screen is covered.</summary>
    public bool Covers => _entities.HasComponent<WGAiAsleepComponent>(_player.LocalEntity);

    protected override bool BeforeDraw(in OverlayDrawArgs args) => Covers;

    protected override void Draw(in OverlayDrawArgs args)
    {
        var skin = WolfgateSkins.Get(_cfg.GetCVar(WolfgateCVars.UiStyle));
        var handle = args.ScreenHandle;
        UIBox2 bounds = args.ViewportBounds;
        handle.DrawRect(bounds, Color.InterpolateBetween(skin.Ink, skin.Accent, Tint).WithAlpha(1f));

        var scale = _ui.RootControl.UIScale;
        var middle = bounds.Center;
        var line = _title.GetLineHeight(scale);
        Write(handle, _title, middle - new Vector2(0f, line), Loc.GetString("wg-ai-core-sleep-title"), scale, skin.Text);
        handle.DrawRect(UIBox2.FromDimensions(middle + new Vector2(-90f, 0.35f * line / scale) * scale, new Vector2(180f, 1f) * scale), skin.AccentDim);
        Write(handle, _text, middle + new Vector2(0f, line), Loc.GetString("wg-ai-core-sleep-hear"), scale, skin.TextMuted);
        Write(handle, _text, middle + new Vector2(0f, line + _text.GetLineHeight(scale)), Loc.GetString("wg-ai-core-sleep-wake"), scale, skin.TextMuted);

        // The core is under the middle of the screen, where the menu finds it though nothing is to be seen.
        Write(handle, _text, middle + new Vector2(0f, line + 3f * _text.GetLineHeight(scale)), Loc.GetString("wg-ai-core-sleep-leave"), scale, skin.TextMuted);
    }

    /// <summary>One centred line.</summary>
    private static void Write(DrawingHandleScreen handle, Font font, Vector2 middle, string text, float scale, Color color)
    {
        var size = handle.GetDimensions(font, text, scale);
        handle.DrawString(font, (middle - size / 2f).Rounded(), text, scale, color);
    }
}
