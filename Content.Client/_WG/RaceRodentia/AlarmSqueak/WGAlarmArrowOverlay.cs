using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;

namespace Content.Client._WG.RaceRodentia.AlarmSqueak;

/// <summary>Draws an arrowhead beside the player's own body, pointing at each spot an alarm squeak came from.</summary>
public sealed class WGAlarmArrowOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    /// <summary>How far from the body the arrowhead sits, in tiles.</summary>
    private const float Distance = 1.3f;

    /// <summary>Half the length of the arrowhead, in tiles.</summary>
    private const float Size = 0.25f;

    private static readonly Color ArrowColor = Color.FromHex("#ffb347");

    private readonly IEntityManager _entMan;
    private readonly IPlayerManager _player;
    private readonly SharedTransformSystem _transform;
    private readonly WGAlarmArrowSystem _arrows;
    private readonly Vector2[] _points = new Vector2[3];

    public WGAlarmArrowOverlay(IEntityManager entMan, IPlayerManager player, SharedTransformSystem transform, WGAlarmArrowSystem arrows)
    {
        _entMan = entMan;
        _player = player;
        _transform = transform;
        _arrows = arrows;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } player)
            return;

        var from = _transform.GetMapCoordinates(player);
        if (from.MapId != args.MapId)
            return;

        args.WorldHandle.SetTransform(Matrix3x2.Identity);
        foreach (var (spot, _) in _arrows.Arrows)
        {
            if (!spot.IsValid(_entMan))
                continue;

            var to = _transform.ToMapCoordinates(spot);
            var offset = to.Position - from.Position;
            if (to.MapId != from.MapId || offset.LengthSquared() < 1f)
                continue;

            var heading = Vector2.Normalize(offset);
            var side = new Vector2(-heading.Y, heading.X);
            var centre = from.Position + heading * Distance;
            _points[0] = centre + heading * Size;
            _points[1] = centre - heading * Size + side * Size * 0.8f;
            _points[2] = centre - heading * Size - side * Size * 0.8f;
            args.WorldHandle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _points, ArrowColor);
        }
    }
}
