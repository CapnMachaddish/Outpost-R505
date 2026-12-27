using System.Numerics;
using Content.Client._WG.QuickSignals;
using Robust.Client.Graphics;

namespace Content.Client.Shuttles.UI;

public partial class ShuttleNavControl
{
    private const float WgQuickSignalMarkerSize = 7f;

    /// <summary>
    /// Draws the locating quick signals the viewing player received: a beating ring round a dot, in the signal's
    /// colour, named as the notice named it and pinned to the plot's edge when out of view.
    /// </summary>
    private void DrawWgQuickSignals(DrawingHandleScreen handle, Matrix3x2 worldToView, EntityUid? map)
    {
        if (map is not { } mapUid)
            return;

        var marks = EntManager.System<WGQuickSignalClientSystem>().Marks;
        if (marks.Count == 0)
            return;

        var mapNet = EntManager.GetNetEntity(mapUid);
        var size = WgQuickSignalMarkerSize * UIScale;
        var inset = size + 2f * UIScale;
        foreach (var mark in marks)
        {
            if (mark.Map != mapNet)
                continue;

            var color = mark.Color.WithAlpha(mark.Alpha);
            var view = Vector2.Transform(mark.Position, worldToView);
            var onScope = WgOnScope(view);
            view = Vector2.Clamp(view, new Vector2(inset), Vector2.Max(new Vector2(inset), new Vector2(PixelSize.X, PixelSize.Y) - new Vector2(inset)));
            handle.DrawCircle(view, size * (0.6f + 0.4f * mark.Pulse), color, false);
            handle.DrawCircle(view, size * 0.3f, color);
            if (!onScope)
                continue;

            var dimensions = handle.GetDimensions(Font, mark.Label, UIScale * 0.8f);
            var labelX = view.X + size + 2f * UIScale + dimensions.X > PixelSize.X
                ? view.X - size - 2f * UIScale - dimensions.X
                : view.X + size + 2f * UIScale;
            WgBeginTag(view, new Vector2(labelX, view.Y - dimensions.Y / 2f), 2, always: true);
            WgTagLine(handle, mark.Label, UIScale * 0.8f, color);
        }
    }
}
