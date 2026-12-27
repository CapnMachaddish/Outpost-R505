namespace Content.Shared._WG.AiSight;

/// <summary>
/// Works out the tiles one eye sees, by the same steps as <c>StationAiVisionSystem</c> but on flat arrays that are used
/// again, so a camera costs microseconds. Not safe to use from two threads at once.
/// </summary>
public sealed class WGSightCaster
{
    private bool[] _opaque = Array.Empty<bool>();
    private int[] _wide = Array.Empty<int>();
    private int[] _straight = Array.Empty<int>();
    private readonly List<int> _corners = new();
    private int _size;

    /// <summary>Adds the tiles an eye sees.</summary>
    /// <param name="front">The way it looks, a quarter turn wide. Zero looks all round.</param>
    /// <param name="occluded">Whether walls stop it.</param>
    public void Cast(Vector2i eye, float range, Vector2i front, bool occluded, Func<Vector2i, bool> opaque, List<Vector2i> seen)
    {
        // The square a camera of 7.5 has always covered: 8 tiles to the left and below, 7 to the right and above.
        var low = (int) MathF.Floor(-range);
        var high = (int) MathF.Floor(range);

        if (!occluded)
        {
            for (var x = low; x <= high; x++)
            {
                for (var y = low; y <= high; y++)
                {
                    if (x * x + y * y <= range * range && InFront(x, y, front))
                        seen.Add(eye + new Vector2i(x, y));
                }
            }

            return;
        }

        Prepare(eye, low, high, opaque);
        var depth = Math.Max(-low, high);

        // Diagonal shadows.
        for (var d = 0; d < depth; d++)
        {
            for (var x = low; x <= high; x++)
            {
                for (var y = low; y <= high; y++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != d + 1 || !Near(_wide, x - low, y - low, d))
                        continue;

                    var i = Index(x - low, y - low);
                    _wide[i] = _opaque[i] ? -1 : d + 1;
                }
            }
        }

        // Straight shadows.
        for (var d = 0; d < depth * 2; d++)
        {
            for (var x = low; x <= high; x++)
            {
                for (var y = low; y <= high; y++)
                {
                    if (Math.Abs(x) + Math.Abs(y) != d + 1 || !Near(_straight, x - low, y - low, d))
                        continue;

                    var i = Index(x - low, y - low);
                    if (_opaque[i])
                        _straight[i] = -1;
                    else if (_wide[i] != 0)
                        _straight[i] = d + 1;
                }
            }
        }

        _straight[Index(-low, -low)] = 1;

        // A wall corner between two walls in sight is in sight too.
        _corners.Clear();
        for (var x = 0; x < _size; x++)
        {
            for (var y = 0; y < _size; y++)
            {
                var i = Index(x, y);
                if (_opaque[i] && _straight[i] == 0
                    && (IsCorner(x, y, 1, 1) || IsCorner(x, y, -1, 1) || IsCorner(x, y, -1, -1) || IsCorner(x, y, 1, -1)))
                    _corners.Add(i);
            }
        }

        foreach (var corner in _corners)
        {
            _straight[corner] = -1;
        }

        for (var x = low; x <= high; x++)
        {
            for (var y = low; y <= high; y++)
            {
                if (_straight[Index(x - low, y - low)] != 0 && InFront(x, y, front))
                    seen.Add(eye + new Vector2i(x, y));
            }
        }
    }

    private void Prepare(Vector2i eye, int low, int high, Func<Vector2i, bool> opaque)
    {
        _size = high - low + 1;
        var count = _size * _size;
        if (_opaque.Length < count)
        {
            _opaque = new bool[count];
            _wide = new int[count];
            _straight = new int[count];
        }

        Array.Clear(_wide, 0, count);
        Array.Clear(_straight, 0, count);
        for (var x = 0; x < _size; x++)
        {
            for (var y = 0; y < _size; y++)
            {
                _opaque[Index(x, y)] = opaque(eye + new Vector2i(x + low, y + low));
            }
        }
    }

    private int Index(int x, int y) => x * _size + y;

    /// <summary>Whether a neighbour of a tile was reached in step <paramref name="d"/>. Tiles outside the square count as not reached, 0.</summary>
    private bool Near(int[] reached, int x, int y, int d)
    {
        for (var nx = x - 1; nx <= x + 1; nx++)
        {
            for (var ny = y - 1; ny <= y + 1; ny++)
            {
                if (nx == x && ny == y)
                    continue;

                var inside = nx >= 0 && ny >= 0 && nx < _size && ny < _size;
                if ((inside ? reached[Index(nx, ny)] : 0) == d)
                    return true;
            }
        }

        return false;
    }

    private bool IsCorner(int x, int y, int dx, int dy)
    {
        var cx = x + dx;
        var cy = y + dy;
        if (cx < 0 || cy < 0 || cx >= _size || cy >= _size)
            return false;

        var diagonal = Index(cx, cy);
        var first = Index(x, cy);
        var second = Index(cx, y);
        return _straight[diagonal] != 0 && _straight[first] != 0 && _straight[second] != 0
            && _opaque[first] && _opaque[second] && !_opaque[diagonal];
    }

    /// <summary>Whether a tile is in the quarter turn in front of an eye, or the eye's own.</summary>
    private static bool InFront(int x, int y, Vector2i front)
    {
        if (front == Vector2i.Zero || x == 0 && y == 0)
            return true;

        var along = x * front.X + y * front.Y;
        return along > 0 && Math.Abs(x * front.Y - y * front.X) <= along;
    }
}
