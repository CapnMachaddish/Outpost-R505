using System.Numerics;
using Content.Shared.CCVar;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._WG.Ghost;

/// <summary>
/// The first line of an entry: a name with its marks, then a remark at the right, then whatever has a fixed width. When there
/// isn't room for all, the remark gives way first, down to nothing, and only then the name.
/// </summary>
public sealed class GhostOrbitTopLine : Control
{
    private const float Gap = 6;

    /// <summary>A remark cut shorter than this says nothing.</summary>
    private const float LeastRemark = 24;

    private readonly GhostOrbitNameLine _name;
    private readonly GhostOrbitText _remark;

    /// <summary>The remark is what the entry is about, such as a distance, so the name gives way to it.</summary>
    public bool KeepRemark;

    /// <summary>What stands before the remark while that is kept: "Faction, Distance, Pointer". It follows a job otherwise.</summary>
    private readonly HashSet<Control> _leading = new();

    public GhostOrbitTopLine(GhostOrbitNameLine name, GhostOrbitText remark)
    {
        _name = name;
        _remark = remark;
        HorizontalExpand = true;
        AddChild(name);
        AddChild(remark);
    }

    public void AddLeading(Control child)
    {
        _leading.Add(child);
        AddChild(child);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var height = 0f;
        foreach (var child in Children)
        {
            child.Measure(availableSize);
            if (child.Visible)
                height = MathF.Max(height, child.DesiredSize.Y);
        }

        return new Vector2(0f, height);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var before = 0f;
        var after = 0f;
        foreach (var child in Children)
        {
            if (child == _name || child == _remark || !child.Visible)
                continue;

            if (KeepRemark && _leading.Contains(child))
                before += child.DesiredSize.X + Gap;
            else
                after += child.DesiredSize.X + Gap;
        }

        var (name, remark) = Share(finalSize.X - before - after, _name.NaturalWidth, _remark.Visible ? _remark.DesiredSize.X : 0f, KeepRemark);
        _name.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(name, finalSize.Y)));

        var remarkLeft = MathF.Max(0f, finalSize.X - after - remark);
        _remark.Arrange(UIBox2.FromDimensions(new Vector2(remarkLeft, 0f), new Vector2(remark, finalSize.Y)));

        var leadingLeft = remarkLeft - before;
        var left = finalSize.X - after + Gap;
        foreach (var child in Children)
        {
            if (child == _name || child == _remark || !child.Visible)
                continue;

            var width = child.DesiredSize.X;
            if (KeepRemark && _leading.Contains(child))
            {
                child.Arrange(UIBox2.FromDimensions(new Vector2(leadingLeft, 0f), new Vector2(width, finalSize.Y)));
                leadingLeft += width + Gap;
                continue;
            }

            child.Arrange(UIBox2.FromDimensions(new Vector2(left, 0f), new Vector2(width, finalSize.Y)));
            left += width + Gap;
        }
        return finalSize;
    }

    /// <summary>How the name and the remark share a width.</summary>
    public static (float Name, float Remark) Share(float width, float name, float remark, bool keepRemark)
    {
        width = MathF.Max(0f, width);
        if (remark <= 0f)
            return (MathF.Min(name, width), 0f);

        if (keepRemark)
        {
            remark = MathF.Min(remark, width);
            return (MathF.Min(name, MathF.Max(0f, width - remark - Gap)), remark);
        }

        name = MathF.Min(name, width);
        var left = MathF.Min(remark, MathF.Max(0f, width - name - Gap));
        return (name, left < MathF.Min(remark, LeastRemark) ? 0f : left);
    }
}

/// <summary>Entries side by side in columns of one width, filled row by row.</summary>
public sealed class GhostOrbitColumns : Control
{
    private const float Gap = 4;

    private readonly int _columns;

    public GhostOrbitColumns(int columns)
    {
        _columns = Math.Max(1, columns);
        HorizontalExpand = true;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var width = ColumnWidth(availableSize.X);
        var total = 0f;
        var line = 0f;
        var at = 0;
        foreach (var child in Children)
        {
            child.Measure(new Vector2(width, float.PositiveInfinity));
            if (!child.Visible)
                continue;

            line = MathF.Max(line, child.DesiredSize.Y);
            if (++at < _columns)
                continue;

            total += line;
            line = 0f;
            at = 0;
        }

        return new Vector2(0f, total + line);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var width = ColumnWidth(finalSize.X);
        var top = 0f;
        var line = 0f;
        var at = 0;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;

            child.Arrange(UIBox2.FromDimensions(new Vector2(at * (width + Gap), top), new Vector2(width, child.DesiredSize.Y)));
            line = MathF.Max(line, child.DesiredSize.Y);
            if (++at < _columns)
                continue;

            top += line;
            line = 0f;
            at = 0;
        }

        return finalSize;
    }

    private float ColumnWidth(float whole) => MathF.Max(0f, (whole - Gap * (_columns - 1)) / _columns);
}

/// <summary>What unfolds from under an opened entry: it grows from nothing to its full height, or at once with reduced motion.</summary>
public sealed class GhostOrbitReveal : Control
{
    /// <summary>Seconds to unfold or fold.</summary>
    private const float Duration = 0.16f;

    private readonly IConfigurationManager _cfg;
    private float _shown;

    /// <summary>Whether it is open, or on its way there.</summary>
    public bool Open { get; private set; }

    public GhostOrbitReveal(Control content)
    {
        _cfg = IoCManager.Resolve<IConfigurationManager>();
        RectClipContent = true;
        Visible = false;
        AddChild(content);
    }

    public void Set(bool open)
    {
        if (Open == open)
            return;

        Open = open;
        if (open)
            Visible = true;
        if (!_cfg.GetCVar(CCVars.ReducedMotion))
            return;

        _shown = open ? 1f : 0f;
        Visible = open;
        InvalidateMeasure();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var goal = Open ? 1f : 0f;
        if (MathF.Abs(_shown - goal) < 0.0001f)
            return;

        var step = args.DeltaSeconds / Duration;
        _shown = Open ? MathF.Min(1f, _shown + step) : MathF.Max(0f, _shown - step);
        InvalidateMeasure();
        if (_shown <= 0f)
            Visible = false;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        var left = 1f - _shown;
        return new Vector2(size.X, size.Y * (1f - left * left));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        // At its full height from the start, so that it is uncovered and not squeezed.
        foreach (var child in Children)
        {
            child.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(finalSize.X, MathF.Max(finalSize.Y, child.DesiredSize.Y))));
        }

        return finalSize;
    }
}
