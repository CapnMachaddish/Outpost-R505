using System.Numerics;

namespace Content.Shared._WG.ShipBody;

/// <summary>Reads a gesture's score. Pure, so the prototypes can be tested against the flash limits.</summary>
public static class WGGestureScore
{
    /// <summary>Seconds a slow fade takes there and back.</summary>
    public const float SlowFade = 1.5f;

    /// <summary>How much of a gesture's depth a slow fade keeps.</summary>
    private const float SlowDepth = 0.6f;

    /// <summary>Seconds over which a colour comes and goes.</summary>
    private const float ColorFade = 0.3f;

    /// <summary>The level of a part at a moment, counted from when that part began.</summary>
    public static float Sample(WGGestureTrack track, float time, float rest)
    {
        var keys = track.Keys;
        if (keys.Count == 0 || time < 0f)
            return track.Before ?? rest;

        if (track.Repeat > 1 && track.Every > 0f)
            time -= Math.Min((int) (time / track.Every), track.Repeat - 1) * track.Every;

        if (time <= keys[0].X)
            return keys[0].Y;

        for (var i = 1; i < keys.Count; i++)
        {
            if (time > keys[i].X)
                continue;

            var span = keys[i].X - keys[i - 1].X;
            return span <= 0f ? keys[i].Y : MathHelper.Lerp(keys[i - 1].Y, keys[i].Y, (time - keys[i - 1].X) / span);
        }

        return keys[^1].Y;
    }

    /// <summary>The same for a player who wants no quick changes: one gentle swell or dip, or a level that is slowly taken and held.</summary>
    public static float SampleSlow(WGGestureTrack track, float time, float rest)
    {
        if (track.Keys.Count == 0 || time < 0f)
            return track.Before ?? rest;

        var furthest = rest;
        var longest = 0f;
        for (var i = 0; i < track.Keys.Count; i++)
        {
            var key = track.Keys[i];
            if (MathF.Abs(key.Y - rest) > MathF.Abs(furthest - rest))
                furthest = key.Y;
            if (i > 0 && track.Keys[i - 1].Y == key.Y && key.Y != rest)
                longest = MathF.Max(longest, key.X - track.Keys[i - 1].X);
        }

        // One that stays at a level is told by the level, so it keeps it. The guard slows the way there.
        if (longest > SlowFade || MathF.Abs(track.Keys[^1].Y - rest) > 0.01f)
            return Sample(track, time, rest);

        return time >= SlowFade ? rest : rest + (furthest - rest) * SlowDepth * MathF.Sin(MathF.PI * time / SlowFade);
    }

    /// <summary>How far a part leans to its track's colour, from 0 to 1.</summary>
    public static float ColorAt(WGGestureTrack track, float time)
    {
        var end = End(track);
        if (track.Color == null || time <= 0f)
            return 0f;

        // A track that ends away from rest holds its colour with its level.
        var fadeOut = track.Keys.Count > 0 && MathF.Abs(track.Keys[^1].Y - Rest(track.Part)) > 0.01f ? 1f : (end - time) / ColorFade;
        return Math.Clamp(MathF.Min(time / ColorFade, fadeOut), 0f, 1f);
    }

    /// <summary>When the last repeat of a track is over.</summary>
    public static float End(WGGestureTrack track)
    {
        return (track.Keys.Count == 0 ? 0f : track.Keys[^1].X) + Math.Max(0, track.Repeat - 1) * track.Every;
    }

    /// <summary>The level a part has when nothing plays.</summary>
    public static float Rest(WGGesturePart part) => part == WGGesturePart.Lamps ? 1f : 0f;

    /// <summary>
    /// The moments a lamp's part sets off from rest, which is when a hull with nothing else to move is knocked on.
    /// </summary>
    public static List<float> Beats(WGGestureTrack track)
    {
        var beats = new List<float>();
        for (var i = 0; i < Math.Max(1, track.Repeat); i++)
        {
            for (var key = 1; key < track.Keys.Count; key++)
            {
                if (MathF.Abs(track.Keys[key - 1].Y - 1f) < 0.05f && MathF.Abs(track.Keys[key].Y - 1f) >= 0.05f)
                    beats.Add(track.Keys[key - 1].X + i * track.Every);
            }
        }

        return beats;
    }

    /// <summary>
    /// What a glow shows in a lamp's place: as much light as the lamp would have moved, so two dips become two blinks.
    /// </summary>
    public static float StandIn(float level) => Math.Clamp(MathF.Abs(level - 1f) * 1.7f, 0f, 1f);

    /// <summary>Which side of the middle a part is on, along the longer way the parts lie.</summary>
    public static bool IsLeft(Vector2 position, Vector2 least, Vector2 most)
    {
        var size = most - least;
        return size.X >= size.Y ? position.X < (least.X + most.X) / 2f : position.Y < (least.Y + most.Y) / 2f;
    }
}
