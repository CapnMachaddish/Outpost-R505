using System.Numerics;
using Content.Shared._Mono.Detection;
using Content.Shared._WG.ShipModules;
using Content.Shared.Shuttles.Components;
using Robust.Client.Graphics;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Client.Shuttles.UI;

public partial class ShuttleNavControl
{
    private static readonly Color WgCriticalColor = Color.FromHex("#FF2A2A");

    /// <summary>Draws a closing red ring and a caption on every hull about to blow that this radar picks up, even one too far to make out.</summary>
    private void DrawWolfgateCriticals(DrawingHandleScreen handle, TransformComponent consoleXform, Matrix3x2 worldToView)
    {
        var ships = EntManager.AllEntityQueryEnumerator<WGShipReactorCriticalComponent, MapGridComponent, TransformComponent>();
        var caption = Loc.GetString("wg-ship-module-redline-radar");
        var time = (float) IoCManager.Resolve<IGameTiming>().RealTime.TotalSeconds;
        while (ships.MoveNext(out var grid, out _, out var map, out var xform))
        {
            if (xform.MapID != consoleXform.MapID || EntManager.HasComponent<FTLComponent>(grid))
                continue;
            if (_consoleEntity != null && GetGridDetected(grid) == DetectionLevel.Undetected)
                continue;

            var centre = Vector2.Transform(Vector2.Transform(map.LocalAABB.Center, _transform.GetWorldMatrix(xform)), worldToView);
            var radius = MathF.Max(12f * UIScale, MathF.Max(map.LocalAABB.Width, map.LocalAABB.Height) / 2f * MinimapScale);
            var reach = radius * 1.8f + 14f * UIScale;
            if (centre.X + reach < 0f || centre.X - reach > PixelSize.X || centre.Y + reach < 0f || centre.Y - reach > PixelSize.Y)
                continue;

            // One ring a second closes on the hull, in step with the countdown.
            var phase = time % 1f;
            handle.DrawCircle(centre, reach + (radius - reach) * phase, WgCriticalColor.WithAlpha(0.3f + 0.7f * phase), false);
            handle.DrawCircle(centre, radius, WgCriticalColor.WithAlpha(0.35f * (1f - phase)));
            handle.DrawCircle(centre, radius, WgCriticalColor, false);

            var size = handle.GetDimensions(Font, caption, UIScale * 0.8f);
            var at = centre + new Vector2(-size.X / 2f, reach + 2f * UIScale);
            handle.DrawString(Font, at + Vector2.One, caption, UIScale * 0.8f, Color.Black.WithAlpha(0.8f));
            handle.DrawString(Font, at, caption, UIScale * 0.8f, WgCriticalColor);
        }
    }
}
