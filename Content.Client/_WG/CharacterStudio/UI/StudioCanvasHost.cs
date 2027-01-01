using System.Numerics;
using Content.Client._WG.CustomMarkings.UI;
using Robust.Client.UserInterface;

namespace Content.Client._WG.CharacterStudio.UI;

/// <summary>
/// Shows the canvas in its middle at the largest whole zoom that fits, so every art pixel is the same size. The mouse
/// wheel zooms in from there, at whole zooms too, and the middle button moves what is seen.
/// </summary>
public sealed class StudioCanvasHost : Control
{
    private const float MinSide = 256;

    /// <summary>The largest an art pixel is zoomed to, in screen pixels.</summary>
    private const int MaxCell = 48;

    private readonly CustomMarkingCanvas _canvas;

    /// <summary>The size of an art pixel zoomed in, in screen pixels; 0 for the whole canvas.</summary>
    private int _cell;

    /// <summary>The art pixel in the middle of the view while zoomed in.</summary>
    private Vector2 _middle;

    private int _size;

    /// <summary>Shows the whole canvas again.</summary>
    public void Fit()
    {
        _cell = 0;
        InvalidateArrange();
    }

    public StudioCanvasHost(CustomMarkingCanvas canvas)
    {
        _canvas = canvas;
        _canvas.MinSize = Vector2.Zero;
        _canvas.Panned += Pan;
        HorizontalExpand = true;
        VerticalExpand = true;
        RectClipContent = true;
        // Controls get no wheel otherwise.
        MouseFilter = MouseFilterMode.Pass;
        AddChild(canvas);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        _canvas.Measure(availableSize);
        return new Vector2(MinSide, MinSide);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        // Other art is seen whole again.
        if (_size != _canvas.Size)
            (_size, _cell) = (_canvas.Size, 0);

        var room = finalSize * UIScale;
        var whole = Whole(room);
        if (_cell <= whole)
            _cell = 0;

        var cell = _cell == 0 ? whole : _cell;
        var side = cell * _size;
        var corner = _cell == 0
            ? new Vector2(Corner(room.X, side / 2f), Corner(room.Y, side / 2f))
            : new Vector2(Corner(room.X, _middle.X * cell), Corner(room.Y, _middle.Y * cell));
        _middle = (room / 2 - corner) / cell;

        var size = new Vector2(side, side) / UIScale;
        if (_canvas.SetSize != size)
            _canvas.SetSize = size;

        _canvas.Measure(size);
        _canvas.Arrange(UIBox2.FromDimensions(corner / UIScale, size));
        return finalSize;

        // Where the canvas starts: in the middle if there is room for all of it, and otherwise with none of the room empty.
        float Corner(float length, float middle)
        {
            return side <= length
                ? MathF.Floor((length - side) / 2)
                : Math.Clamp(MathF.Round(length / 2 - middle), MathF.Ceiling(length) - side, 0);
        }
    }

    /// <summary>The largest zoom at which all of the canvas fits.</summary>
    private int Whole(Vector2 room)
    {
        return (int) MathF.Max(1, MathF.Floor(MathF.Min(room.X, room.Y) / _canvas.Size));
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        base.MouseWheel(args);
        if (args.Delta.Y == 0)
            return;

        Zoom(args.Delta.Y > 0, args.GlobalPixelPosition.Position - GlobalPixelPosition);
        args.Handle();
    }

    /// <summary>Zooms in or out by a step, with what is at a point of the view, in screen pixels, staying there.</summary>
    public void Zoom(bool closer, Vector2 at)
    {
        var room = (Vector2) PixelSize;
        var whole = Whole(room);
        var cell = _cell == 0 ? whole : _cell;
        var next = closer
            ? Math.Min(cell + Math.Max(1, cell / 4), Math.Max(MaxCell, whole))
            : Math.Max(cell - Math.Max(1, cell / 5), whole);
        if (next == cell)
            return;

        _middle = (at - _canvas.PixelPosition) / cell + (room / 2 - at) / next;
        _cell = next;
        InvalidateArrange();
    }

    /// <summary>Moves the canvas along with the mouse, in screen pixels.</summary>
    public void Pan(Vector2 by)
    {
        if (_cell == 0)
            return;

        _middle -= by / _cell;
        InvalidateArrange();
    }
}
