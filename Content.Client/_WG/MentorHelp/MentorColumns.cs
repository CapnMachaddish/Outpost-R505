using System.Numerics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// Three columns: the outer two at their minimum widths, the middle taking what is left. The middle is measured last,
/// against the width it will get, so its text wraps to fit instead of pushing the right column off the window.
/// </summary>
public sealed class MentorColumns : Control
{
    private const float Separation = 6;

    private readonly Control _left;
    private readonly Control _middle;
    private readonly Control _right;

    public MentorColumns(Control left, Control middle, Control right)
    {
        _left = left;
        _middle = middle;
        _right = right;
        AddChild(left);
        AddChild(middle);
        AddChild(right);
    }

    private static float Fixed(Control column)
    {
        return column.Visible ? column.MinWidth : 0;
    }

    /// <summary>The middle's left edge and width within a total width.</summary>
    private (float X, float Width) Middle(float total)
    {
        var left = Fixed(_left);
        var right = Fixed(_right);
        var x = left + (left > 0 ? Separation : 0);
        var end = total - right - (right > 0 ? Separation : 0);
        return (x, Math.Max(0, end - x));
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var height = 0f;
        foreach (var column in new[] { _left, _right })
        {
            if (!column.Visible)
                continue;

            column.Measure(new Vector2(column.MinWidth, availableSize.Y));
            height = Math.Max(height, column.DesiredSize.Y);
        }

        var total = float.IsFinite(availableSize.X)
            ? availableSize.X
            : Fixed(_left) + Fixed(_right) + _middle.MinWidth + 2 * Separation;
        var (_, width) = Middle(total);
        if (_middle.Visible)
        {
            _middle.Measure(new Vector2(width, availableSize.Y));
            height = Math.Max(height, _middle.DesiredSize.Y);
        }

        return new Vector2(Fixed(_left) + Fixed(_right) + _middle.MinWidth + 2 * Separation, height);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var left = Fixed(_left);
        var right = Fixed(_right);
        if (_left.Visible)
            _left.Arrange(UIBox2.FromDimensions(0, 0, left, finalSize.Y));

        if (_right.Visible)
            _right.Arrange(UIBox2.FromDimensions(Math.Max(0, finalSize.X - right), 0, right, finalSize.Y));

        if (_middle.Visible)
        {
            var (x, width) = Middle(finalSize.X);
            _middle.Arrange(UIBox2.FromDimensions(x, 0, width, finalSize.Y));
        }

        return finalSize;
    }
}
