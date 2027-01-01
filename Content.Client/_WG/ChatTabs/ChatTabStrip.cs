using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.ChatTabs;

/// <summary>
/// Holds the row of tab buttons at their own height and clips it to the width it is given, scrolled sideways when the
/// tabs don't all fit. It lays the row out once per pass, at one size, so the tabs sit still from the first frame.
/// </summary>
public sealed class ChatTabStrip : Control
{
    /// <summary>How far one notch of the mouse wheel scrolls the row, in UI pixels.</summary>
    private const float WheelStep = 40;

    /// <summary>How wide the shade over an edge with more tabs past it is, in UI pixels.</summary>
    private const float CueWidth = 18;

    private readonly Control _row;
    private readonly OverflowCue _cue;
    private float _offset;

    public ChatTabStrip(Control row)
    {
        _row = row;
        RectClipContent = true;
        MouseFilter = MouseFilterMode.Pass;
        AddChild(row);

        // Over the row, so it is drawn after the tabs.
        _cue = new OverflowCue(this);
        AddChild(_cue);
    }

    /// <summary>How far the row is scrolled from its start, in UI pixels.</summary>
    public float Offset => _offset;

    /// <summary>Whether the row is wider than the room it has.</summary>
    public bool Overflows => _row.DesiredSize.X > Size.X;

    /// <summary>Whether tabs are hidden past the left edge.</summary>
    public bool MoreLeft => _offset > 0.5f;

    /// <summary>Whether tabs are hidden past the right edge.</summary>
    public bool MoreRight => _row.DesiredSize.X - Size.X - _offset > 0.5f;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _row.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
        _cue.Measure(availableSize);

        // As tall as the tabs and as narrow as it is made: the row scrolls rather than widening the chat box.
        return new Vector2(0, _row.DesiredSize.Y);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var width = MathF.Max(_row.DesiredSize.X, finalSize.X);
        _offset = Math.Clamp(_offset, 0, width - finalSize.X);

        // Whole pixels, so the labels don't shimmer between two as the row scrolls.
        _row.Arrange(UIBox2.FromDimensions(new Vector2(-MathF.Round(_offset), 0), new Vector2(width, finalSize.Y)));
        _cue.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        return finalSize;
    }

    /// <summary>Scrolls as little as it takes to show the row from <paramref name="left"/> to <paramref name="right"/>.</summary>
    public void ScrollIntoView(float left, float right)
    {
        var offset = _offset;
        if (left < offset)
            offset = left;
        else if (right > offset + Size.X)
            offset = right - Size.X;

        SetOffset(offset);
    }

    private void SetOffset(float offset)
    {
        if (offset == _offset)
            return;

        _offset = offset;
        InvalidateArrange();
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);

        if (!Overflows)
            return;

        var delta = args.Delta.X != 0 ? args.Delta.X : -args.Delta.Y;
        SetOffset(_offset + delta * WheelStep);
        args.Handle();
    }

    /// <summary>
    /// A shade over each edge with tabs past it, fading into the row, with a small arrow pointing to them. Clicks
    /// go through it to the tabs.
    /// </summary>
    private sealed class OverflowCue : Control
    {
        private const int ShadeSteps = 8;

        private readonly ChatTabStrip _strip;

        public OverflowCue(ChatTabStrip strip)
        {
            _strip = strip;
            MouseFilter = MouseFilterMode.Ignore;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);

            var left = _strip.MoreLeft;
            var right = _strip.MoreRight;
            if (!left && !right)
                return;

            var shade = _strip.TryGetStyleProperty<Color>(ChatTabChevron.StylePropertyShade, out var styledShade)
                ? styledShade
                : Color.Black.WithAlpha(0.75f);
            var arrow = _strip.TryGetStyleProperty<Color>(ChatTabChevron.StylePropertyColor, out var styledArrow)
                ? styledArrow
                : Color.White;

            if (left)
                DrawEdge(handle, false, shade, arrow);
            if (right)
                DrawEdge(handle, true, shade, arrow);
        }

        private void DrawEdge(DrawingHandleScreen handle, bool right, Color shade, Color arrow)
        {
            var width = CueWidth * UIScale;
            var height = PixelSize.Y;
            var step = width / ShadeSteps;

            // Solid at the edge, gone where it meets the row.
            for (var i = 0; i < ShadeSteps; i++)
            {
                var x = right ? PixelSize.X - (i + 1) * step : i * step;
                var alpha = shade.A * (1 - i / (float) ShadeSteps);
                handle.DrawRect(new UIBox2(x, 0, x + step, height), shade.WithAlpha(alpha));
            }

            var center = new Vector2(right ? PixelSize.X - width / 3 : width / 3, height / 2f);
            ChatTabChevron.DrawTriangle(handle, center, ChatTabChevron.HalfWidth * 0.8f * UIScale,
                right ? ChatTabChevronDirection.Right : ChatTabChevronDirection.Left, arrow);
        }
    }
}
