using System.Numerics;
using Content.Client._WG.FontAwesome;
using Content.Client._WG.Stylesheets;
using Content.Shared._WG.CCVar;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;

namespace Content.Client._WG.TidyMagnet;

/// <summary>
/// Marks the area, drop-off and disposal unit of the magnet whose window is open, each with a label. While staff pick a
/// place, it also outlines what is under the pointer and says there whether it fits.
/// </summary>
public sealed partial class WGTidyMagnetAreaOverlay : Overlay
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IResourceCache _resources = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly EntityUid _magnet;
    private readonly WGTidyMagnetPickSystem _pick;
    private readonly SharedTransformSystem _transform;
    private readonly WGTidyMagnetWindow _window;
    private readonly Font _font;
    private readonly Font _icons;

    private const string AreaIcon = "expand";
    private const string TargetIcon = "box-open";
    private const string UnitIcon = "trash-can";
    private const string PickIcon = "crosshairs";

    public override OverlaySpace Space => OverlaySpace.WorldSpace | OverlaySpace.ScreenSpace;

    public WGTidyMagnetAreaOverlay(EntityUid magnet, WGTidyMagnetWindow window)
    {
        IoCManager.InjectDependencies(this);
        _magnet = magnet;
        _pick = _entities.System<WGTidyMagnetPickSystem>();
        _transform = _entities.System<SharedTransformSystem>();
        _window = window;
        _font = new VectorFont(_resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 10);
        _icons = WGFontAwesome.Font(WGFontAwesomeStyle.Solid, 10);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_window.State is not { } state || !_entities.TryGetComponent(_magnet, out TransformComponent? xform) ||
            xform.MapID != args.MapId || xform.GridUid is not { } grid || xform.ParentUid != grid)
            return;

        var skin = WolfgateSkins.Get(_config.GetCVar(WolfgateCVars.UiStyle));
        var matrix = _transform.GetWorldMatrix(grid);
        var settings = _window.Edited;
        var area = settings.Rectangle && !state.Hull
            ? new Box2(TileOf(xform.LocalPosition) - new Vector2(settings.West, settings.South),
                TileOf(xform.LocalPosition) + new Vector2(settings.East + 1, settings.North + 1))
            : (Box2?) null;
        WGTidyPick? pick = _pick.Magnet == _magnet && _ui.CurrentlyHovered is IViewportControl
            ? _pick.Look(_eye.PixelToMap(_input.MouseScreenPosition))
            : null;

        if (args.Space == OverlaySpace.WorldSpace)
        {
            DrawOutlines(args.WorldHandle, matrix, skin, xform.LocalPosition, area, pick);
            return;
        }

        if (args.ViewportControl is not { } viewport)
            return;

        var handle = args.ScreenHandle;
        var scale = (viewport as Control)?.UIScale ?? 1f;
        var top = area is { } box
            ? new Vector2(box.Center.X, box.Top)
            : xform.LocalPosition + new Vector2(0f, settings.Reach);
        Label(handle, viewport.WorldToScreen(Vector2.Transform(top, matrix)), scale, AreaIcon,
            Loc.GetString("wg-tidy-magnet-label-area"), skin.Accent, skin.Ink);

        if (state.TargetSpot is { } target)
        {
            Label(handle, viewport.WorldToScreen(Vector2.Transform(TileOf(target) + new Vector2(0.5f, 1f), matrix)), scale, TargetIcon,
                Loc.GetString("wg-tidy-magnet-label-target"), skin.Caution, skin.Ink);
        }

        if (state.OverflowSpot is { } unit)
        {
            Label(handle, viewport.WorldToScreen(Vector2.Transform(TileOf(unit) + new Vector2(0.5f, 1f), matrix)), scale, UnitIcon,
                Loc.GetString(state.OverflowLinked ? "wg-tidy-magnet-label-unit" : "wg-tidy-magnet-label-unit-nearest"),
                skin.Text, skin.Ink);
        }

        if (pick is not { } hovered)
            return;

        // Beside the pointer: what is being picked, and under it what is there.
        var mouse = _input.MouseScreenPosition.Position + new Vector2(18f, 14f) * scale;
        var line = Text(handle, mouse, scale, PickIcon,
            Loc.GetString(_pick.Overflow ? "wg-tidy-magnet-pick-unit" : "wg-tidy-magnet-pick-target"), skin.Text, skin.Ink);
        Text(handle, mouse + new Vector2(0f, line + 2f * scale), scale, hovered.Fits ? "check" : "xmark", hovered.Text,
            hovered.Fits ? skin.Good : skin.Danger, skin.Ink);
    }

    private void DrawOutlines(DrawingHandleWorld handle, Matrix3x2 matrix, WolfgateSkin skin, Vector2 magnet, Box2? area, WGTidyPick? pick)
    {
        var state = _window.State!;
        handle.SetTransform(matrix);
        if (area is { } box)
        {
            handle.DrawRect(box, skin.Accent.WithAlpha(0.08f));
            handle.DrawRect(box, skin.Accent.WithAlpha(0.7f), false);
        }
        else
        {
            handle.DrawCircle(magnet, _window.Edited.Reach, skin.Accent.WithAlpha(0.08f));
            handle.DrawCircle(magnet, _window.Edited.Reach, skin.Accent.WithAlpha(0.7f), false);
        }

        if (state.TargetSpot is { } target)
            handle.DrawRect(TileBox(TileOf(target)), skin.Caution.WithAlpha(0.8f), false);
        if (state.OverflowSpot is { } unit)
            handle.DrawRect(TileBox(TileOf(unit)), skin.Text.WithAlpha(0.8f), false);

        if (pick is { Tile: { } tile } hovered)
        {
            var color = hovered.Fits ? skin.Good : skin.Danger;
            handle.DrawRect(TileBox(tile), color.WithAlpha(0.2f));
            handle.DrawRect(TileBox(tile), color, false);
        }

        handle.SetTransform(Matrix3x2.Identity);
    }

    /// <summary>Draws a label centred above a point on the screen.</summary>
    private void Label(DrawingHandleScreen handle, Vector2 point, float scale, string icon, string text, Color color, Color back)
    {
        var width = handle.GetDimensions(_font, text, scale).X + 18f * scale;
        Text(handle, point - new Vector2(width / 2f, 20f * scale), scale, icon, text, color, back);
    }

    /// <summary>Draws an icon and a text on a dark strip, and gives the strip's height.</summary>
    private float Text(DrawingHandleScreen handle, Vector2 at, float scale, string icon, string text, Color color, Color back)
    {
        var size = handle.GetDimensions(_font, text, scale);
        var pad = new Vector2(4f, 2f) * scale;
        var gap = 18f * scale;
        handle.DrawRect(UIBox2.FromDimensions(at - pad, new Vector2(size.X + gap, size.Y) + pad * 2f), back.WithAlpha(0.75f));
        if (WGFontAwesome.TryGetGlyph(icon, out var glyph))
            handle.DrawString(_icons, at, glyph, scale, color);
        handle.DrawString(_font, at + new Vector2(gap, 0f), text, scale, color);
        return size.Y + pad.Y * 2f;
    }

    private static Box2 TileBox(Vector2 corner)
    {
        return new Box2(corner, corner + Vector2.One);
    }

    /// <summary>The lower left corner of the tile a place in the grid is on.</summary>
    private static Vector2 TileOf(Vector2 position)
    {
        return new Vector2(MathF.Floor(position.X), MathF.Floor(position.Y));
    }
}
