using System.Runtime.CompilerServices;
using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>
/// What is known about liquids until the map changes, so that still water costs little. An addition to the original
/// that gives the same results; every write to <see cref="Map"/> during a tick has to go through <see cref="SetMap"/>.
/// </summary>
public sealed partial class PowderSimulation
{
    // Pixels that level-water searches may look at in vain in a tick. After that, gaps inside walls no longer count as
    // gaps. Liquid can't enter them, but the original searches for them again and again, and draws random numbers for
    // each, which took seconds a tick in a large pool with walls in it. Liquid levels as before; only the numbers differ.
    private const int MostSearched = 1_000_000;

    private readonly bool[] _liquid = new bool[ElementCount];

    // For each row, one stretch known to hold a single element and no wall. Type 0 for none.
    private readonly int[] _runType = new int[YRes];
    private readonly int[] _runFrom = new int[YRes];
    private readonly int[] _runTo = new int[YRes];

    // Connected liquids. Pools only ever grow and merge within a tick, so one can seem larger than it is, never smaller.
    private int[] _poolAt = Array.Empty<int>();
    private int[] _poolParent = Array.Empty<int>();
    private int[] _poolHole = Array.Empty<int>();
    private int _pools;
    private bool _poolsKnown;
    private bool _poolsChanged;
    private int _poolsFailed;
    private int _searched;
    private bool _wallsFilled;

    // A pixel emptied last, in case it is filled again at once, as when two particles swap. -1 for none.
    private int _emptied = -1;

    private void InitLiquids()
    {
        for (var type = 0; type < ElementCount; type++)
        {
            _liquid[type] = Elements[type].Falldown == 2;
        }
    }

    /// <summary>Forgets everything, before a tick rebuilds the map.</summary>
    private void ForgetLiquids()
    {
        Array.Clear(_runType);
        _poolsKnown = false;
        _wallsFilled = false;
        _emptied = -1;
        _searched = 0;
        _poolsFailed = 0;
    }

    /// <summary>Changes what is at a pixel.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetMap(int x, int y, int entry)
    {
        Map[y * XRes + x] = entry;
        _runType[y] = 0;
        if (_poolsKnown)
            UpdatePools(x, y, entry);
    }

    /// <summary>The first column from one towards an end where a row holds anything but plain <paramref name="type"/>.</summary>
    private int SkipRun(int y, int type, int from, int step, int end)
    {
        if (_runType[y] != type || from < _runFrom[y] || from > _runTo[y])
        {
            if (!IsPlain(from, y, type))
                return from;

            _runType[y] = type;
            _runFrom[y] = _runTo[y] = from;
        }

        var x = (step > 0 ? _runTo[y] : _runFrom[y]) + step;
        if (step > 0 ? x >= end : x <= end)
            return end;

        while (x != end && IsPlain(x, y, type))
        {
            x += step;
        }

        if (step > 0)
            _runTo[y] = x - 1;
        else
            _runFrom[y] = x + 1;

        return x;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsPlain(int x, int y, int type)
    {
        return Typ(Map[y * XRes + x]) == type && Walls[(y >> CellShift) * XCells + (x >> CellShift)] == 0;
    }

    /// <summary>Whether liquid at a pixel certainly has no gap below it to level out into.</summary>
    private bool IsLevel(int x, int y)
    {
        // Finding pools takes as long as looking at every pixel twice, so small searches come first.
        var fill = !_wallsFilled && _searched >= MostSearched;
        if (fill || _poolsFailed > MaxParticles && (!_poolsKnown || _poolsChanged))
        {
            _wallsFilled |= fill;
            FindPools();
        }

        if (!_poolsKnown)
            return false;

        NoteEmptied();
        var pool = _poolAt[y * XRes + x];
        return pool != 0 && _poolHole[PoolOf(pool)] <= y;
    }

    private void FindPools()
    {
        if (_poolAt.Length == 0)
        {
            _poolAt = new int[MaxParticles];
            _poolParent = new int[MaxParticles / 2 + YRes];
            _poolHole = new int[MaxParticles / 2 + YRes];
        }

        var map = Map;
        var poolAt = _poolAt;
        var liquid = _liquid;
        _pools = 0;
        _poolsKnown = true;
        _poolsChanged = false;
        _poolsFailed = 0;
        _emptied = -1;
        for (var y = 0; y < YRes; y++)
        {
            var row = y * XRes;
            var left = 0;
            for (var x = 0; x < XRes; x++)
            {
                var at = row + x;
                if (!liquid[Typ(map[at])])
                {
                    poolAt[at] = 0;
                    left = 0;
                    continue;
                }

                var up = y > 0 ? poolAt[at - XRes] : 0;
                if (left == 0)
                    left = up != 0 ? PoolOf(up) : NewPool();
                else if (up != 0 && up != left)
                    left = Join(left, up);

                poolAt[at] = left;
                if (y > 0 && map[at - XRes] == 0 && _poolHole[left] < y - 1 && IsGap(x, y - 1))
                    _poolHole[left] = y - 1;
            }
        }
    }

    private int NewPool()
    {
        var pool = ++_pools;
        _poolParent[pool] = pool;
        _poolHole[pool] = -1;
        return pool;
    }

    private int PoolOf(int pool)
    {
        var parent = _poolParent;
        while (parent[pool] != pool)
        {
            pool = parent[pool] = parent[parent[pool]];
        }

        return pool;
    }

    private int Join(int one, int other)
    {
        one = PoolOf(one);
        other = PoolOf(other);
        if (one == other)
            return one;

        _poolParent[other] = one;
        _poolHole[one] = Math.Max(_poolHole[one], _poolHole[other]);
        return one;
    }

    /// <summary>Whether an empty pixel counts as one that liquid could move to.</summary>
    private bool IsGap(int x, int y) => !_wallsFilled || EvalMove(Pt.WATR, x, y) != 0;

    /// <summary>Marks the pixel emptied last as a gap, if it still is one.</summary>
    private void NoteEmptied()
    {
        var at = _emptied;
        _emptied = -1;
        if (at < 0 || at + XRes >= MaxParticles || _poolAt[at + XRes] == 0)
            return;

        var y = at / XRes;
        var below = PoolOf(_poolAt[at + XRes]);
        if (_poolHole[below] < y && IsGap(at - y * XRes, y))
            _poolHole[below] = y;
    }

    private void UpdatePools(int x, int y, int entry)
    {
        _poolsChanged = true;
        var at = y * XRes + x;
        if (entry == 0)
        {
            NoteEmptied();
            _emptied = at;
            return;
        }

        if (_emptied == at)
            _emptied = -1;

        if (!_liquid[Typ(entry)])
            return;

        var pool = _poolAt[at];
        if (pool == 0)
        {
            if (_pools + 1 >= _poolParent.Length)
            {
                _poolsKnown = false;
                return;
            }

            pool = NewPool();
        }

        if (x > 0 && _poolAt[at - 1] != 0)
            pool = Join(_poolAt[at - 1], pool);
        if (x + 1 < XRes && _poolAt[at + 1] != 0)
            pool = Join(_poolAt[at + 1], pool);
        if (y > 0 && _poolAt[at - XRes] != 0)
            pool = Join(_poolAt[at - XRes], pool);
        if (y + 1 < YRes && _poolAt[at + XRes] != 0)
            pool = Join(_poolAt[at + XRes], pool);

        pool = PoolOf(pool);
        _poolAt[at] = pool;
        if (y > 0 && Map[at - XRes] == 0 && at - XRes != _emptied && _poolHole[pool] < y - 1 && IsGap(x, y - 1))
            _poolHole[pool] = y - 1;
    }

    /// <summary>
    /// Moves liquid to a gap lower down in the liquid it is part of. Looks at pixels and draws numbers in the original's
    /// order, but keeps one pixel waiting for each stretch where the original keeps them all.
    /// </summary>
    private bool FloodWater(int x, int y, int i)
    {
        if (Map[y * XRes + x] == 0 || IsLevel(x, y))
            return false;

        var originalX = x;
        var originalY = y;
        var looked = 0;
        var map = Map;
        var visited = _visited;
        var liquid = _liquid;
        Array.Clear(visited);
        _coords.Clear();
        _coords.Push(x, y);
        do
        {
            _coords.Pop(out x, out y);
            var row = y * XRes;
            var x1 = x;
            var x2 = x;
            while (x1 >= Cell && liquid[Typ(map[row + x1 - 1])] && !visited[row + x1 - 1])
            {
                x1--;
            }

            while (x2 < XRes - Cell && liquid[Typ(map[row + x2 + 1])] && !visited[row + x2 + 1])
            {
                x2++;
            }

            looked += x2 - x1 + 8;
            if (y - 1 <= originalY)
            {
                Array.Fill(visited, true, row + x1, x2 - x1 + 1);
            }
            else
            {
                for (var x3 = x1; x3 <= x2; x3++)
                {
                    if (map[row - XRes + x3] == 0)
                    {
                        // There is probably a free place somewhere on this line, so try one at random before the first.
                        var place = Random.Between(x3, x2);
                        if (map[row - XRes + place] == 0 && EvalMove(Parts[i].Type, place, y - 1) != 0)
                            x3 = place;
                        else if (EvalMove(Parts[i].Type, x3, y - 1) == 0)
                            continue;

                        Move(i, originalX, originalY, x3, y - 1);
                        return true;
                    }

                    visited[row + x3] = true;
                }
            }

            if (y >= Cell + 1)
                PushRow(y - 1, x1, x2, originalY);
            if (y < YRes - Cell - 1)
                PushRow(y + 1, x1, x2, originalY);
        }
        while (_coords.Count > 0);

        _poolsFailed += looked;
        _searched += looked;
        return false;
    }

    private void PushRow(int y, int x1, int x2, int originalY)
    {
        var row = y * XRes;
        var map = Map;
        var liquid = _liquid;
        var visited = _visited;
        var below = y - 1 > originalY;
        var waiting = false;
        for (var x = x1; x <= x2; x++)
        {
            var next = liquid[Typ(map[row + x])] && !visited[row + x];
            if (waiting && !next)
                _coords.Push(x - 1, y);

            waiting = next;

            // A gap that can't be moved into draws a number each time it is looked at, and liquid under one never counts
            // as visited, so pixels beside and below it are looked at again too.
            if (below && next && x < x2 && liquid[Typ(map[row + x + 1])] && !visited[row + x + 1] &&
                (map[row - XRes + x] == 0 || map[row - XRes + x - 1] == 0 || map[row - XRes + x + 1] == 0 ||
                 y - 2 > originalY && map[row - XRes * 2 + x] == 0))
            {
                _coords.Push(x, y);
            }
        }

        if (waiting)
            _coords.Push(x2, y);
    }
}
