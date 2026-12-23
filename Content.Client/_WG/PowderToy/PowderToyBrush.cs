using Content.Client._WG.PowderToy.Engine;

namespace Content.Client._WG.PowderToy;

/// <summary>What a mouse button paints: an element, a wall or a tool.</summary>
public readonly record struct PowderToyBrush(PowderToyBrushKind Kind, int Id, int Variant = 0)
{
    public static readonly PowderToyBrush Eraser = new(PowderToyBrushKind.Element, Pt.NONE);

    /// <summary>Paints one stroke.</summary>
    public void Paint(PowderToySession session, Vector2i from, Vector2i to, int radius)
    {
        var id = Id;
        var variant = Variant;
        var dx = (float) (to.X - from.X);
        var dy = (float) (to.Y - from.Y);
        switch (Kind)
        {
            case PowderToyBrushKind.Element:
                session.Stroke(from, to, (sim, x, y) => sim.Paint(x, y, radius, id, variant));
                break;
            case PowderToyBrushKind.Wall:
                // A fan blows the way it is dragged.
                var length = MathF.Sqrt(dx * dx + dy * dy);
                var blowX = length > 0 ? dx / length * 0.5f : 0;
                var blowY = length > 0 ? dy / length * 0.5f : 0;
                session.Stroke(from, to, (sim, x, y) => sim.PaintWall(x, y, radius, (byte) id, blowX, blowY));
                break;
            case PowderToyBrushKind.Tool:
                session.Edit(sim => sim.UseTool(to.X, to.Y, radius, (PowderTool) id, dx, dy));
                break;
        }
    }

    /// <summary>What right click does with this brush: walls erase walls, and everything else erases particles.</summary>
    public PowderToyBrush Opposite()
    {
        return Kind == PowderToyBrushKind.Wall ? new PowderToyBrush(PowderToyBrushKind.Wall, PowderWall.None) : Eraser;
    }
}

public enum PowderToyBrushKind : byte
{
    Element,
    Wall,
    Tool,
}
