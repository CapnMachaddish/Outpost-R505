using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Client._WG.RaceResomi.AlarmCall;

/// <summary>Draws a ring where an alarm call came from, and beside the player's own body an arrow the way it pointed.</summary>
public sealed class WGAlarmCallOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    /// <summary>How far from the body the arrow starts, in tiles.</summary>
    private const float Distance = 1.1f;

    /// <summary>Length of the arrow and half its width, in tiles.</summary>
    private const float Length = 0.7f;
    private const float HalfWidth = 0.22f;

    private const float RingRadius = 0.45f;

    private static readonly Color MarkColor = Color.FromHex("#ff6b4a");

    private readonly IEntityManager _entMan;
    private readonly IPlayerManager _player;
    private readonly SharedTransformSystem _transform;
    private readonly WGAlarmCallMarkSystem _marks;
    private readonly Vector2[] _points = new Vector2[3];

    public WGAlarmCallOverlay(IEntityManager entMan, IPlayerManager player, SharedTransformSystem transform, WGAlarmCallMarkSystem marks)
    {
        _entMan = entMan;
        _player = player;
        _transform = transform;
        _marks = marks;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } player)
            return;

        var from = _transform.GetMapCoordinates(player);
        if (from.MapId != args.MapId)
            return;

        args.WorldHandle.SetTransform(Matrix3x2.Identity);
        foreach (var (spot, aim, _) in _marks.Marks)
        {
            if (!spot.IsValid(_entMan) || !aim.IsValid(_entMan))
                continue;

            var at = _transform.ToMapCoordinates(spot);
            var pointed = _transform.ToMapCoordinates(aim).Position - at.Position;
            if (at.MapId != from.MapId || pointed == Vector2.Zero)
                continue;

            args.WorldHandle.DrawCircle(at.Position, RingRadius, MarkColor, false);

            var heading = Vector2.Normalize(pointed);
            var side = new Vector2(-heading.Y, heading.X) * HalfWidth;
            var tail = from.Position + heading * Distance;
            _points[0] = tail + heading * Length;
            _points[1] = tail + side;
            _points[2] = tail - side;
            args.WorldHandle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _points, MarkColor);
        }
    }
}
