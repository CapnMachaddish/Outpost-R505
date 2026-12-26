using System.Numerics;
using Content.Shared._Mono.Radar;
using Content.Shared._WG.Performance;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Mono.Radar;

/// <summary>
/// Most of what a radar sees is parts bolted to ships, and what is sent of those never changes as the ship moves. Each
/// player's client holds them by grid, and a grid's parts are sent again only once the radar sees other parts of it, or
/// one of them changed. What a radar may see is worked out for each player, so nothing is shared between them, and
/// every <see cref="WGRadarCVars.BoltedInterval"/> rather than on every request.
/// </summary>
public sealed partial class RadarBlipSystem
{
    /// <summary>The bolted blips a client holds of one grid: how many, and the sum of their stamps.</summary>
    private readonly record struct WGSentGrid(int Count, ulong Sum, NetEntity Net);

    /// <summary>The bolted blips a report has of one grid.</summary>
    private sealed class WGGridParts
    {
        public EntityUid Grid;
        public ulong Sum;
        public readonly List<WGEntry> Blips = new();
    }

    private readonly Dictionary<ICommonSession, Dictionary<EntityUid, WGSentGrid>> _wgSentGrids = new();
    private readonly Dictionary<EntityUid, WGGridParts> _wgGridParts = new();
    private readonly Stack<WGGridParts> _wgSpareParts = new();
    private WGGridParts? _wgLastParts;
    private ulong _wgStamps;

    /// <summary>When each player was last given the bolted blips, and by which radar.</summary>
    private readonly Dictionary<ICommonSession, (GameTick At, EntityUid Radar)> _wgLastBolted = new();

    /// <summary>
    /// Whether an answer looks at the bolted blips: when the client holds none or holds another radar's, and once an
    /// interval. In between the client keeps drawing those it holds, which move with their grid.
    /// </summary>
    private bool WGBoltedDue(ICommonSession session, EntityUid radar, bool fresh)
    {
        var now = _wgTiming.CurTick;
        if (!fresh && _wgSentGrids.ContainsKey(session) && _wgLastBolted.TryGetValue(session, out var last)
            && last.Radar == radar && now >= last.At && now.Value - last.At.Value < WGBoltedTicks())
            return false;

        _wgLastBolted[session] = (now, radar);
        return true;
    }

    /// <summary>
    /// A stamp no blip has had. Consecutive numbers are scrambled (splitmix64), so two different sets of blips don't
    /// add up to the same sum.
    /// </summary>
    private ulong WGNextStamp()
    {
        unchecked
        {
            var stamp = ++_wgStamps * 0x9E3779B97F4A7C15UL;
            stamp = (stamp ^ (stamp >> 30)) * 0xBF58476D1CE4E5B9UL;
            stamp = (stamp ^ (stamp >> 27)) * 0x94D049BB133111EBUL;
            stamp ^= stamp >> 31;
            return stamp == 0 ? 1 : stamp;
        }
    }

    private void WGClearParts()
    {
        foreach (var parts in _wgGridParts.Values)
        {
            parts.Blips.Clear();
            parts.Sum = 0;
            _wgSpareParts.Push(parts);
        }

        _wgGridParts.Clear();
        _wgLastParts = null;
    }

    /// <summary>Counts a bolted blip as seen in the report being built. Neighbouring blips are mostly on one grid.</summary>
    private void WGNoteBolted(WGEntry entry)
    {
        var grid = entry.Xform.ParentUid;
        var parts = _wgLastParts;
        if (parts == null || parts.Grid != grid)
        {
            if (!_wgGridParts.TryGetValue(grid, out parts))
            {
                parts = _wgSpareParts.TryPop(out var spare) ? spare : new WGGridParts();
                parts.Grid = grid;
                _wgGridParts[grid] = parts;
            }

            _wgLastParts = parts;
        }

        parts.Sum = unchecked(parts.Sum + entry.Stamp);
        parts.Blips.Add(entry);
    }

    /// <summary>
    /// Adds the bolted blips the player's client doesn't hold as they are now, and names the grids it has to drop.
    /// Answers arrive in order, so what was last sent is what the client holds, unless it says it holds nothing.
    /// </summary>
    private void WGAddBolted(GiveBlipsEvent answer, ICommonSession session, bool fresh)
    {
        if (!_wgSentGrids.TryGetValue(session, out var sent))
        {
            _wgSentGrids[session] = sent = new Dictionary<EntityUid, WGSentGrid>();
            fresh = true;
        }

        answer.WGFresh = fresh;
        if (fresh)
            sent.Clear();

        foreach (var (grid, held) in sent)
        {
            if (_wgGridParts.ContainsKey(grid))
                continue;

            answer.WGDropped.Add(held.Net);
            sent.Remove(grid);
        }

        foreach (var (grid, parts) in _wgGridParts)
        {
            if (sent.TryGetValue(grid, out var held))
            {
                if (held.Count == parts.Blips.Count && held.Sum == parts.Sum)
                    continue;

                answer.WGDropped.Add(held.Net);
            }

            sent[grid] = new WGSentGrid(parts.Blips.Count, parts.Sum, GetNetEntity(grid));
            foreach (var entry in parts.Blips)
            {
                var config = WGConfigIndex(entry.Config, ref _wgLastConfig);
                ushort? gridConfig = entry.GridConfig is { } onGrid ? WGConfigIndex(onGrid, ref _wgLastGridConfig) : null;
                answer.WGBolted.Add(new(entry.Net, entry.Coordinates, Vector2.Zero, entry.Rotation, config, gridConfig));
            }
        }
    }
}
