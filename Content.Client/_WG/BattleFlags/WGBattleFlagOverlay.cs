using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Client._WG.BattleFlags;

/// <summary>
/// Draws each raised flag: its staff as one textured quad, then its cloth as a textured mesh over the simulated
/// points, furthest fold first, lit by how squarely each part faces the eye.
/// </summary>
public sealed class WGBattleFlagOverlay : Overlay
{
    /// <summary>Brightness of cloth seen edge-on, what facing the eye adds, and what leaning to the lit side adds.</summary>
    private const float EdgeLight = 0.5f;

    private const float FacingLight = 0.5f;
    private const float SideLight = 0.22f;
    private const float DarkestLight = 0.42f;

    private const int Cells = FlagCloth.Columns * FlagCloth.Rows;

    private readonly Dictionary<EntityUid, FlagCloth> _cloths;

    /// <summary>Managed buffers: Draw must not allocate.</summary>
    private readonly DrawVertexUV2DColor[] _vertices = new DrawVertexUV2DColor[Cells * 6];

    private readonly Vector2[] _world = new Vector2[FlagCloth.Across * FlagCloth.Down];
    private readonly Color[] _light = new Color[FlagCloth.Across * FlagCloth.Down];
    private readonly int[] _order = new int[Cells];
    private readonly float[] _depth = new float[Cells];

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public WGBattleFlagOverlay(Dictionary<EntityUid, FlagCloth> cloths)
    {
        _cloths = cloths;
        // Drawn after everything up to the mobs: with no depth of its own an overlay goes down first, under every
        // machine and body in view.
        ZIndex = (int) Content.Shared.DrawDepth.DrawDepth.OverMobs;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.MapId == MapId.Nullspace)
            return;

        var handle = args.WorldHandle;
        foreach (var cloth in _cloths.Values)
        {
            if (!cloth.Laid || cloth.MapId != args.MapId)
                continue;

            var foot = Vector2.Transform(cloth.Foot, cloth.FrameMatrix);
            var head = Vector2.Transform(cloth.Head, cloth.FrameMatrix);
            var reach = cloth.PoleSize.Y + cloth.ClothSize.X + cloth.ClothSize.Y;
            if (!args.WorldAABB.Intersects(Box2.CenteredAround(foot, new Vector2(reach * 2f, reach * 2f))))
                continue;

            DrawStaff(handle, cloth, foot, head);
            DrawCloth(handle, cloth);
        }
    }

    private static void DrawStaff(DrawingHandleWorld handle, FlagCloth cloth, Vector2 foot, Vector2 head)
    {
        var along = head - foot;
        var middle = (foot + head) / 2f;
        var box = Box2.CenteredAround(middle, new Vector2(cloth.PoleSize.X, along.Length()));
        // The texture stands butt-down, so it is turned from straight up to the way the staff points.
        handle.DrawTextureRect(cloth.PoleTexture, new Box2Rotated(box, new Angle(along) - Angle.FromDegrees(90), middle));
    }

    private void DrawCloth(DrawingHandleWorld handle, FlagCloth cloth)
    {
        for (var row = 0; row < FlagCloth.Down; row++)
        {
            for (var column = 0; column < FlagCloth.Across; column++)
            {
                var index = FlagCloth.Index(column, row);
                var point = cloth.Points[index];
                _world[index] = Vector2.Transform(new Vector2(point.X, point.Y), cloth.FrameMatrix);

                var (facing, side) = cloth.Slope(column, row);
                var light = Math.Clamp(EdgeLight + FacingLight * facing + SideLight * side, DarkestLight, 1f);
                _light[index] = new Color(light, light, light);
            }
        }

        // Folds nearer the eye are drawn over those behind them.
        for (var cell = 0; cell < Cells; cell++)
        {
            var column = cell % FlagCloth.Columns;
            var row = cell / FlagCloth.Columns;
            var depth = cloth.Points[FlagCloth.Index(column, row)].Z + cloth.Points[FlagCloth.Index(column + 1, row)].Z
                        + cloth.Points[FlagCloth.Index(column, row + 1)].Z + cloth.Points[FlagCloth.Index(column + 1, row + 1)].Z;

            var slot = cell;
            while (slot > 0 && _depth[slot - 1] > depth)
            {
                _depth[slot] = _depth[slot - 1];
                _order[slot] = _order[slot - 1];
                slot--;
            }

            _depth[slot] = depth;
            _order[slot] = cell;
        }

        var written = 0;
        for (var i = 0; i < Cells; i++)
        {
            var column = _order[i] % FlagCloth.Columns;
            var row = _order[i] / FlagCloth.Columns;
            var topLeft = Vertex(column, row);
            var topRight = Vertex(column + 1, row);
            var bottomLeft = Vertex(column, row + 1);
            var bottomRight = Vertex(column + 1, row + 1);

            _vertices[written++] = topLeft;
            _vertices[written++] = topRight;
            _vertices[written++] = bottomLeft;
            _vertices[written++] = topRight;
            _vertices[written++] = bottomRight;
            _vertices[written++] = bottomLeft;
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, cloth.ClothTexture,
            new ReadOnlySpan<DrawVertexUV2DColor>(_vertices, 0, written));
    }

    /// <summary>A mesh corner. Texture coordinates run up from the image's bottom edge, so the top row is 1.</summary>
    private DrawVertexUV2DColor Vertex(int column, int row)
    {
        var index = FlagCloth.Index(column, row);
        var uv = new Vector2(column / (float) FlagCloth.Columns, 1f - row / (float) FlagCloth.Rows);
        return new DrawVertexUV2DColor(_world[index], uv, _light[index]);
    }
}
