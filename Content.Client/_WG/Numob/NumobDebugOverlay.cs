using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;

namespace Content.Client._WG.Numob;

/// <summary>
/// Draws each numob's short debug text above it, stacking labels so they don't overlap. The mob nearest the cursor
/// shows its whole text.
/// </summary>
public sealed class NumobDebugOverlay : Overlay
{
    private const float Padding = 4f;
    private const float Gap = 2f;
    private const float HeadOffset = 0.75f;
    private const int MaxTries = 256;
    private const float ReferenceHeight = 1080f;
    private const float HoverRange = 64f;

    private static readonly Color Fill = Color.FromHex("#101014E6");
    private static readonly Color Outline = Color.FromHex("#C8C8C8");

    private readonly NumobDebugSystem _system;
    private readonly SharedTransformSystem _transform;
    private readonly EntityQuery<TransformComponent> _xformQuery;
    private readonly Font _font;
    private readonly IInputManager _input;

    private string? _fullBrief;
    private string? _fullDetail;
    private string _full = string.Empty;

    private readonly List<Label> _labels = new();
    private readonly List<UIBox2> _placed = new();
    private readonly Dictionary<EntityUid, (string Text, float Scale, Vector2 Size)> _sizes = new();

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public NumobDebugOverlay(IEntityManager entManager, IResourceCache cache, IInputManager input,
        NumobDebugSystem system)
    {
        _system = system;
        _input = input;
        _transform = entManager.System<SharedTransformSystem>();
        _xformQuery = entManager.GetEntityQuery<TransformComponent>();
        _font = new VectorFont(cache.GetResource<FontResource>("/Fonts/RobotoMono/RobotoMono-Regular.ttf"), 12);
    }

    /// <summary>Measures, places and draws a label for every mob in view.</summary>
    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl == null)
            return;

        var handle = args.ScreenHandle;
        var control = args.ViewportControl as Control;
        var scale = MathF.Max(control?.UIScale ?? 1f, args.ViewportBounds.Height / ReferenceHeight);
        // The viewport can be wider than the part of it on screen, so boxes are kept inside what shows.
        var view = args.ViewportBounds;
        var bounds = new UIBox2(view.Left, view.Top, view.Right, view.Bottom);
        if (control != null)
        {
            var shown = control.GlobalPixelRect;
            bounds = new UIBox2(
                // The outline is drawn one pixel left of the box.
                MathF.Max(bounds.Left, shown.Left) + 1f,
                MathF.Max(bounds.Top, shown.Top),
                MathF.Min(bounds.Right, shown.Right),
                MathF.Min(bounds.Bottom, shown.Bottom));
        }

        scale = MathF.Round(scale * 4f) / 4f;
        var padding = MathF.Round(Padding * scale);
        var gap = MathF.Round(Gap * scale);

        _labels.Clear();
        _placed.Clear();

        // Only the mob nearest the cursor shows its whole text, or the labels cover the screen.
        var mouse = _input.MouseScreenPosition.Position;
        EntityUid? hovered = null;
        var nearest = HoverRange * scale;
        foreach (var uid in _system.Text.Keys)
        {
            if (!_xformQuery.TryGetComponent(uid, out var at) || at.MapID != args.MapId)
                continue;

            var distance = (args.ViewportControl.WorldToScreen(_transform.GetWorldPosition(at)) - mouse).Length();
            if (distance >= nearest)
                continue;

            nearest = distance;
            hovered = uid;
        }

        _system.Hover(hovered);

        foreach (var (uid, brief) in _system.Text)
        {
            if (!_xformQuery.TryGetComponent(uid, out var xform) || xform.MapID != args.MapId)
                continue;

            var world = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Contains(world))
                continue;

            var text = brief;
            if (uid == hovered && _system.Detail.TryGetValue(uid, out var detail))
            {
                if (!ReferenceEquals(_fullBrief, brief) || !ReferenceEquals(_fullDetail, detail))
                {
                    _fullBrief = brief;
                    _fullDetail = detail;
                    _full = $"{brief}\n{detail}";
                }

                text = _full;
            }

            var mob = args.ViewportControl.WorldToScreen(world);
            var lift = (args.ViewportControl.WorldToScreen(world + new Vector2(HeadOffset, 0f)) - mob).Length();
            if (!_sizes.TryGetValue(uid, out var cached)
                || !ReferenceEquals(cached.Text, text)
                || cached.Scale != scale)
            {
                var measured = handle.GetDimensions(_font, text, scale) + new Vector2(padding * 2f);
                cached = (text, scale, new Vector2(MathF.Ceiling(measured.X), MathF.Ceiling(measured.Y)));
                _sizes[uid] = cached;
            }

            var size = cached.Size;
            _labels.Add(new Label(uid, text, mob, lift, size));
        }

        if (_sizes.Count > _system.Text.Count * 2)
            _sizes.Clear();

        _labels.Sort(static (a, b) =>
        {
            var order = b.Mob.Y.CompareTo(a.Mob.Y);
            return order != 0 ? order : a.Uid.CompareTo(b.Uid);
        });

        foreach (var label in _labels)
        {
            var size = label.Size;
            var startLeft = MathF.Floor(Math.Clamp(label.Mob.X - size.X / 2f, bounds.Left,
                Math.Max(bounds.Left, bounds.Right - size.X)));
            var startTop = MathF.Floor(Math.Clamp(label.Mob.Y - label.Lift - size.Y, bounds.Top,
                Math.Max(bounds.Top, bounds.Bottom - size.Y)));
            var left = startLeft;
            var top = startTop;

            for (var i = 0; i < MaxTries; i++)
            {
                var hit = false;

                foreach (var other in _placed)
                {
                    if (left >= other.Right + gap || left + size.X + gap <= other.Left ||
                        top >= other.Bottom + gap || top + size.Y + gap <= other.Top)
                        continue;

                    top = other.Top - gap - size.Y;
                    hit = true;
                    break;
                }

                if (!hit)
                    break;

                if (top < bounds.Top)
                {
                    top = startTop;
                    left += size.X + gap;
                }
            }

            // A box pushed sideways stays on screen, over another box if there is no room left.
            left = Math.Clamp(left, bounds.Left, Math.Max(bounds.Left, bounds.Right - size.X));

            var box = UIBox2.FromDimensions(new Vector2(left, top), size);
            _placed.Add(box);

            if (left != startLeft || top != startTop)
                handle.DrawLine(new Vector2(box.Center.X, box.Bottom), label.Mob, Outline);
        }

        for (var i = 0; i < _labels.Count; i++)
        {
            var box = _placed[i];
            handle.DrawRect(box, Fill);
            handle.DrawRect(box, Outline, false);
            handle.DrawString(_font, box.TopLeft + new Vector2(padding), _labels[i].Text, scale, Color.White);
        }
    }

    /// <summary>One mob's label before placement: its screen position, head lift and box size.</summary>
    private readonly record struct Label(EntityUid Uid, string Text, Vector2 Mob, float Lift, Vector2 Size);
}
