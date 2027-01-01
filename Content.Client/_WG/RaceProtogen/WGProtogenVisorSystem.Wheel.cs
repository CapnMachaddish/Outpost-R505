using System.Numerics;
using Content.Client.UserInterface.Controls;
using Robust.Client.GameObjects;

namespace Content.Client._WG.RaceProtogen;

// Where the wheel of a visor or a screen opens.
public sealed partial class WGProtogenVisorSystem
{
    [Dependency] private TransformSystem _transform = default!;

    /// <summary>How far a body reaches from its middle, in tiles.</summary>
    private const float BodyReach = 0.6f;

    /// <summary>
    /// Opens a wheel at the mouse, or beside the body when it would lie over that, so its face stays in sight while it changes.
    /// </summary>
    public void OpenBeside(RadialMenu wheel, EntityUid uid)
    {
        var screen = (Vector2) _display.ScreenSize;
        var at = _input.MouseScreenPosition.Position;
        var where = _transform.GetMapCoordinates(uid);
        if (where.MapId == _eye.CurrentEye.Position.MapId)
        {
            var body = _eye.WorldToScreen(where.Position);
            var tile = (_eye.WorldToScreen(where.Position + Vector2.UnitX) - body).Length();
            // The window of a wheel is a little larger than its outer ring.
            at = Beside(at, body, BodyReach * tile, wheel.MinSize.X / 2f * _ui.WindowRoot.UIScale, screen);
        }

        wheel.OpenCenteredAt(at / screen);
    }

    /// <summary>The middle of a wheel that covers no body, as near to where it was wanted as there is room for.</summary>
    /// <param name="reach">How far the body reaches from its middle.</param>
    /// <param name="radius">How far the wheel does.</param>
    public static Vector2 Beside(Vector2 wanted, Vector2 body, float reach, float radius, Vector2 screen)
    {
        // A wheel near the edge is moved until all of it is on the screen, which can put it over the body.
        wanted = Inside(wanted);
        var nearest = Vector2.Clamp(wanted, body - new Vector2(reach, reach), body + new Vector2(reach, reach));
        if ((wanted - nearest).Length() >= radius)
            return wanted;

        var step = reach + radius;
        var right = wanted.X >= body.X;
        var roomRight = body.X + step + radius <= screen.X;
        var roomLeft = body.X - step - radius >= 0f;
        if (roomRight != roomLeft)
            right = roomRight;
        else if (!roomRight)
            right = body.X < screen.X / 2f;

        return Inside(new Vector2(body.X + (right ? step : -step), body.Y));

        Vector2 Inside(Vector2 point)
        {
            var edge = Vector2.Min(new Vector2(radius, radius), screen / 2f);
            return Vector2.Clamp(point, edge, screen - edge);
        }
    }
}
