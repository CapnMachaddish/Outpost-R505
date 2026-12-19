using System.Numerics;
using Content.Shared._WG.Augments;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.Input;

namespace Content.Client._WG.Augments.UI;

/// <summary>
/// The character drawn large, facing south. Hovering a part outlines its sprite's contour; clicking it selects it, and
/// the selection stays outlined. A part with no sprite (a missing limb) falls back to a box where it would be. A custom
/// body is picked by the art of its own parts.
/// </summary>
public sealed partial class WGAugmentDoll : Control
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IResourceManager _resources = default!;

    /// <summary>Screen pixels per sprite pixel, fewer for a body that is larger than a human.</summary>
    public float SpriteScale { get; private set; } = MaxScale;

    private const float MaxScale = 10f;
    private const float MinScale = 4f;
    private const float SpriteSize = 32f;
    private const float BorderWidth = 2f;

    /// <summary>The outline of the part under the mouse, and of the picked one.</summary>
    public Color HoverColor = Color.FromHex("#EDE6D2");
    public Color SelectedColor = Color.FromHex("#F2A54A");

    private readonly SpriteView _view;
    private readonly Control _outlines;
    private EntityUid? _entity;
    private WGAugmentBodyShape? _body;

    public WGAugmentPlace? Hovered { get; private set; }
    public WGAugmentPlace? Selected { get; set; }

    /// <summary>Raised when a region is clicked.</summary>
    public event Action<WGAugmentPlace>? OnRegionPressed;

    /// <summary>Raised when the hovered region changes, with null when the mouse leaves the body.</summary>
    public event Action<WGAugmentPlace?>? OnRegionHovered;

    public WGAugmentDoll()
    {
        IoCManager.InjectDependencies(this);
        var size = new Vector2(SpriteSize * MaxScale);
        SetSize = size;
        MouseFilter = MouseFilterMode.Stop;

        _view = new Content.Client._WG.BodyRig.BodyRigSpriteView
        {
            SetSize = size,
            Stretch = SpriteView.StretchMode.None,
            Scale = new Vector2(MaxScale),
            OverrideDirection = Direction.South,
            MouseFilter = MouseFilterMode.Ignore,
        };
        AddChild(_view);
        AddChild(_outlines = new Outlines(this) { SetSize = size, MouseFilter = MouseFilterMode.Ignore });
    }

    /// <summary>Shows an entity on the doll.</summary>
    public void SetEntity(EntityUid? uid)
    {
        _entity = uid;
        _view.SetEntity(uid);
    }

    /// <summary>Picks parts by a custom body's art from now on, or by the humanoid's sprites.</summary>
    public void SetBody(WGAugmentBodyShape? body)
    {
        _body = body;
        var reach = body?.Reach ?? SpriteSize / 2;
        SpriteScale = Math.Clamp(MathF.Floor(SpriteSize * MaxScale / (2 * reach)), MinScale, MaxScale);
        var size = new Vector2(MathF.Max(SpriteSize * MaxScale, 2 * reach * SpriteScale));
        SetSize = size;
        _view.SetSize = size;
        _view.Scale = new Vector2(SpriteScale);
        _outlines.SetSize = size;
    }

    /// <summary>The doll's middle, in sprite pixels.</summary>
    private Vector2 Middle => SetSize / (2 * SpriteScale);

    /// <summary>Where a region's sprite sits: its mask, its top-left corner in doll pixels, and its scale.</summary>
    private readonly record struct Placed(WGAugmentMask Mask, Vector2 Origin, Vector2 Scale);

    /// <summary>The region's sprite as the doll draws it now, or null if the part has none showing.</summary>
    private Placed? Shape(WGAugmentPlace region)
    {
        if (_entity is not { } uid || !_entities.TryGetComponent(uid, out SpriteComponent? sprite))
            return null;

        if (_body != null)
        {
            return _body.Masks.TryGetValue(region, out var drawn)
                ? new Placed(drawn, Middle + _body.Origin * sprite.Scale, sprite.Scale)
                : null;
        }

        if (!WGAugmentRegions.IsHumanoid(region)
            || !_entities.System<SpriteSystem>().LayerMapTryGet((uid, sprite), WGAugmentRegions.Layer(region), out var index, false)
            || sprite[index] is not SpriteComponent.Layer { Visible: true, ActualRsi: { } rsi } layer
            || WGAugmentMask.Of(_resources, rsi.Path, layer.State.Name, rsi.Size) is not { } mask)
            return null;

        // The sprite is drawn centered on the doll, the layer shifted by its offset (in meters, y up).
        var offset = new Vector2(layer.Offset.X, -layer.Offset.Y) * EyeManager.PixelsPerMeter;
        var scale = sprite.Scale;
        var origin = Middle + (offset - new Vector2(mask.Width, mask.Height) / 2) * scale;
        return new Placed(mask, origin, scale);
    }

    private WGAugmentPlace? RegionAt(Vector2 position)
    {
        var pixel = position / SpriteScale;
        if (_body != null)
        {
            if (!_entities.TryGetComponent(_entity, out SpriteComponent? sprite))
                return null;

            var at = (pixel - Middle) / sprite.Scale - _body.Origin;
            return _body.At((int) MathF.Floor(at.X), (int) MathF.Floor(at.Y));
        }

        foreach (var region in WGAugmentRegions.HitOrder)
        {
            if (Shape(region) is { } shape)
            {
                var local = (pixel - shape.Origin) / shape.Scale;
                if (shape.Mask.Contains((int) MathF.Floor(local.X), (int) MathF.Floor(local.Y)))
                    return region;
            }
            else if (WGAugmentRegions.Bounds(region).Contains(pixel))
            {
                return region;
            }
        }

        return null;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        SetHovered(RegionAt(args.RelativePosition));
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        SetHovered(null);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || RegionAt(args.RelativePosition) is not { } region)
            return;

        Selected = region;
        OnRegionPressed?.Invoke(region);
        args.Handle();
    }

    private void SetHovered(WGAugmentPlace? region)
    {
        if (Hovered == region)
            return;

        Hovered = region;
        OnRegionHovered?.Invoke(region);
    }

    /// <summary>Draws the outlines over the sprite: a solid border along the part's contour and a see-through fill.</summary>
    private sealed class Outlines(WGAugmentDoll doll) : Control
    {
        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            if (doll.MouseFilter == MouseFilterMode.Ignore)
                return;
            if (doll.Selected is { } selected)
                Outline(handle, selected, doll.SelectedColor);
            if (doll.Hovered is { } hovered && hovered != doll.Selected)
                Outline(handle, hovered, doll.HoverColor);
        }

        private void Outline(DrawingHandleScreen handle, WGAugmentPlace region, Color color)
        {
            var toScreen = doll.SpriteScale * UIScale;
            var fill = color.WithAlpha(0.25f);
            var border = BorderWidth * UIScale;

            if (doll.Shape(region) is not { } shape)
            {
                // A limb this body lacks is nowhere on it.
                if (doll._body != null || !WGAugmentRegions.IsHumanoid(region))
                    return;

                var bounds = WGAugmentRegions.Bounds(region);
                var box = new UIBox2(bounds.TopLeft * toScreen, bounds.BottomRight * toScreen);
                handle.DrawRect(box, fill);
                handle.DrawRect(box, color, filled: false);
                handle.DrawRect(new UIBox2(box.TopLeft + Vector2.One, box.BottomRight - Vector2.One), color, filled: false);
                return;
            }

            Vector2 Screen(float x, float y) => (shape.Origin + new Vector2(x, y) * shape.Scale) * toScreen;

            foreach (var (x, y) in shape.Mask.Pixels)
                handle.DrawRect(new UIBox2(Screen(x, y), Screen(x + 1, y + 1)), fill);

            // Each edge is a line along a pixel side; widen it inward-and-outward into a bar.
            foreach (var edge in shape.Mask.Edges)
            {
                var from = Screen(edge.Left, edge.Top);
                var to = Screen(edge.Right, edge.Bottom);
                var half = new Vector2(border / 2);
                handle.DrawRect(new UIBox2(Vector2.Min(from, to) - half, Vector2.Max(from, to) + half), color);
            }
        }
    }
}
