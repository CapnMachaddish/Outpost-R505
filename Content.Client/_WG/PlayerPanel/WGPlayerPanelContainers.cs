using System.Linq;
using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._WG.PlayerPanel;

/// <summary>
/// A heading on the left and its buttons on the right. The buttons take a second line when the two don't fit side by side.
/// </summary>
public sealed class WGPanelHeadingRow : Container
{
    private const float Gap = 12;

    public readonly Control Heading;
    public readonly Control Actions;

    /// <summary>The most room the actions stretch to; 0 keeps them as wide as they are.</summary>
    public float StretchTo { get; init; }

    public WGPanelHeadingRow(Control heading, Control actions)
    {
        Heading = heading;
        Actions = actions;
        AddChild(heading);
        AddChild(actions);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        Heading.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
        Actions.Measure(availableSize);
        var stacked = Stacked(availableSize.X);
        var width = stacked
            ? Math.Max(Heading.DesiredSize.X, Actions.DesiredSize.X)
            : Heading.DesiredSize.X + Actions.DesiredSize.X;
        var height = stacked
            ? 2 * WGPlayerPanelSizes.Button + WGPlayerPanelSizes.IconGap
            : WGPlayerPanelSizes.Button;
        return new Vector2(Math.Min(width, availableSize.X), Math.Max(height, Heading.DesiredSize.Y));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var stacked = Stacked(finalSize.X);
        Heading.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(Math.Min(Heading.DesiredSize.X, finalSize.X), WGPlayerPanelSizes.Button)));
        var room = stacked ? finalSize.X : finalSize.X - Heading.DesiredSize.X - Gap;
        var width = StretchTo > 0 ? Math.Min(room, StretchTo) : Math.Min(Math.Max(room, 0), Actions.DesiredSize.X);
        var place = stacked
            ? new Vector2(0, WGPlayerPanelSizes.Button + WGPlayerPanelSizes.IconGap)
            : new Vector2(finalSize.X - width, 0);
        Actions.Arrange(UIBox2.FromDimensions(place, new Vector2(width, WGPlayerPanelSizes.Button)));
        return finalSize;
    }

    private bool Stacked(float width)
    {
        return Actions.DesiredSize.X > 0 && Heading.DesiredSize.X + Gap + Actions.DesiredSize.X > width;
    }
}

/// <summary>
/// Controls in a row that never reaches past its width: one of them takes the room that is left, and when there is none,
/// some give theirs up in a set order.
/// </summary>
public sealed class WGPanelSqueezeRow : Container
{
    private readonly List<(Control Child, float Floor)> _shrink = new();
    private Control? _fill;

    public float Separation { get; init; }

    /// <summary>Takes the room that is left over.</summary>
    public void Fill(Control child)
    {
        _fill = child;
    }

    /// <summary>Gives its room up when there isn't enough, after those named before, down to a part of the row.</summary>
    public void Shrink(Control child, float floor = 0)
    {
        child.RectClipContent = true;
        _shrink.Add((child, floor));
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = Vector2.Zero;
        foreach (var child in Children)
        {
            child.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
            if (child.Visible)
                size = new Vector2(size.X + child.DesiredSize.X, Math.Max(size.Y, child.DesiredSize.Y));
        }

        size.X += Gaps();
        return Vector2.Min(size, availableSize);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var widths = new Dictionary<Control, float>();
        var over = Gaps() - finalSize.X;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            widths[child] = child.DesiredSize.X;
            over += child.DesiredSize.X;
        }

        foreach (var (child, floor) in _shrink)
        {
            if (over <= 0 || !widths.TryGetValue(child, out var width))
                continue;

            var cut = Math.Clamp(width - floor * finalSize.X, 0, over);
            widths[child] = width - cut;
            over -= cut;
        }

        if (over < 0 && _fill != null && widths.ContainsKey(_fill))
            widths[_fill] -= over;

        var x = 0f;
        foreach (var child in Children)
        {
            if (!widths.TryGetValue(child, out var width))
                continue;

            child.Arrange(UIBox2.FromDimensions(new Vector2(x, 0), new Vector2(width, finalSize.Y)));
            x += width + Separation;
        }

        return finalSize;
    }

    private float Gaps()
    {
        return Math.Max(0, Children.Count(child => child.Visible) - 1) * Separation;
    }
}

/// <summary>
/// Controls in a row of which one wraps its text. The others get the width they need first, that one what is left. The
/// engine's box offers each the room of those after it as well, so it can take a text for one line that gets two.
/// </summary>
public sealed class WGPanelTextRow : Container
{
    private readonly Control _text;
    private readonly float _separation;

    public WGPanelTextRow(float separation, Control text, params Control[] row)
    {
        _separation = separation;
        _text = text;
        HorizontalExpand = true;
        foreach (var control in row)
        {
            AddChild(control);
        }
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var others = 0f;
        var height = 0f;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            others += _separation;
            if (child == _text)
                continue;

            child.Measure(new Vector2(float.PositiveInfinity, availableSize.Y));
            others += child.DesiredSize.X;
            height = Math.Max(height, child.DesiredSize.Y);
        }

        others = Math.Max(0, others - _separation);
        _text.Measure(new Vector2(Math.Max(0, availableSize.X - others), availableSize.Y));
        return new Vector2(Math.Min(others + _text.DesiredSize.X, availableSize.X), Math.Max(height, _text.DesiredSize.Y));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var others = -_separation;
        foreach (var child in Children)
        {
            if (child.Visible)
                others += _separation + (child == _text ? 0 : child.DesiredSize.X);
        }

        var x = 0f;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            var width = child == _text ? Math.Max(0, finalSize.X - others) : child.DesiredSize.X;
            child.Arrange(UIBox2.FromDimensions(new Vector2(x, 0), new Vector2(width, finalSize.Y)));
            x += width + _separation;
        }

        return finalSize;
    }
}

/// <summary>
/// Columns of one width whose rows are as high as they need to be. The engine's grid swaps its two gaps between measuring
/// and arranging, so with different ones its rows run over what stands under it.
/// </summary>
public sealed class WGPanelGrid : Container
{
    private readonly Vector2 _gap;
    private int _columns = 1;

    public int Columns
    {
        get => _columns;
        set
        {
            if (_columns == value)
                return;

            _columns = value;
            InvalidateMeasure();
        }
    }

    public WGPanelGrid(float across, float down)
    {
        _gap = new Vector2(across, down);
        HorizontalExpand = true;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = ColumnWidth(availableSize.X);
        var widest = 0f;
        foreach (var child in Children)
        {
            child.Measure(new Vector2(width, float.PositiveInfinity));
            widest = Math.Max(widest, child.DesiredSize.X);
        }

        var heights = Heights();
        var size = new Vector2(widest * Columns + _gap.X * (Columns - 1), heights.Sum() + _gap.Y * Math.Max(0, heights.Count - 1));
        return Vector2.Min(size, availableSize);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var width = ColumnWidth(finalSize.X);
        var heights = Heights();
        var index = 0;
        var y = 0f;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            var column = index % Columns;
            var height = heights[index / Columns];
            child.Arrange(UIBox2.FromDimensions(new Vector2(column * (width + _gap.X), y), new Vector2(width, height)));
            if (column == Columns - 1)
                y += height + _gap.Y;

            index++;
        }

        return finalSize;
    }

    private float ColumnWidth(float width)
    {
        return Math.Max(0, (width - _gap.X * (Columns - 1)) / Columns);
    }

    /// <summary>Each row's height, from what its controls asked for.</summary>
    private List<float> Heights()
    {
        var heights = new List<float>();
        var index = 0;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            if (index % Columns == 0)
                heights.Add(0);

            heights[heights.Count - 1] = Math.Max(heights[heights.Count - 1], child.DesiredSize.Y);
            index++;
        }

        return heights;
    }
}

/// <summary>A name, or a time, and what belongs to it. <see cref="WGPanelLines"/> gives the names of a block one width.</summary>
public sealed class WGPanelLine : BoxContainer
{
    /// <summary>Holds the name and has the width all names of the block have.</summary>
    public readonly Control Slot;
    public readonly Label Key;

    public WGPanelLine(Label key, int separation, params Control[] rest)
    {
        Orientation = LayoutOrientation.Horizontal;
        SeparationOverride = separation;
        HorizontalExpand = true;
        MinHeight = WGPlayerPanelSizes.Line;
        Key = key;
        key.MinHeight = WGPlayerPanelSizes.Line;
        key.VAlign = Label.VAlignMode.Center;
        key.VerticalAlignment = VAlignment.Top;
        Slot = new Control { RectClipContent = true, VerticalAlignment = VAlignment.Top };
        Slot.AddChild(key);
        AddChild(Slot);
        foreach (var control in rest)
        {
            AddChild(control);
        }
    }
}

/// <summary>Lines under each other whose names are all as wide as the widest, within two limits.</summary>
public sealed class WGPanelLines : BoxContainer
{
    private readonly float _least;
    private readonly float _most;

    public WGPanelLines(int separation, float least = 0, float most = WGPlayerPanelSizes.NamesMax)
    {
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = separation;
        HorizontalExpand = true;
        _least = least;
        _most = most;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var widest = _least;
        foreach (var child in Children)
        {
            if (child is not WGPanelLine line)
                continue;

            line.Key.Measure(new Vector2(float.PositiveInfinity, float.PositiveInfinity));
            widest = Math.Max(widest, line.Key.DesiredSize.X);
        }

        widest = Math.Min(MathF.Ceiling(widest), _most);
        foreach (var child in Children)
        {
            // Only on a change, or each layout would ask for another.
            if (child is WGPanelLine line && !MathHelper.CloseTo(line.Slot.SetWidth, widest))
                line.Slot.SetWidth = widest;
        }

        return base.MeasureOverride(availableSize);
    }
}
