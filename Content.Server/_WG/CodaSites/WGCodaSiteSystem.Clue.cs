using Content.Server._WG.Rests;

namespace Content.Server._WG.CodaSites;

/// <summary>What the sites' people can say of the Rests: the topic "stillwater" is answered with a bearing and a distance.</summary>
public sealed partial class WGCodaSiteSystem
{
    /// <summary>The topic whose lines are given the nearest Rest's bearing and distance.</summary>
    public const string StillWaterTopic = "stillwater";

    [Dependency] private WGRestSystem _rests = default!;

    /// <summary>The compass bearing and the kilometres from something to the nearest Rest on its map, if it has one.</summary>
    public (int Bearing, int Km)? StillWater(EntityUid from)
    {
        var xform = Transform(from);
        if (xform.MapUid is not { } map)
            return null;

        var here = _transform.GetWorldPosition(xform);
        if (_rests.Nearest(map, here) is not { } rest)
            return null;

        var to = rest.Position - here;
        var degrees = (int) MathF.Round(MathF.Atan2(to.X, to.Y) * 180f / MathF.PI + 360f) % 360;
        return (degrees, Math.Max(1, (int) MathF.Round(to.Length() / 1000f)));
    }
}
