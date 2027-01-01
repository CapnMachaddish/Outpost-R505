using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Robust.Client.Graphics;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client.Clickable;

internal sealed partial class ClickMapManager
{
    /// <summary>The click maps of states that got other pictures than they were loaded with (WGMadeSprites).</summary>
    private readonly Dictionary<RSI.State, RsiClickMapData> _madeMaps = new();

    /// <summary>The states each made sprite was made with. It may show others' since.</summary>
    private readonly Dictionary<RSI, List<RSI.State>> _madeStates = new();

    /// <summary>The click map that has a state of an RSI. The frames of a custom body share states of the standing one's RSI, which has theirs.</summary>
    private bool TryGetClickMap(RSI rsi, RSI.StateId state, [NotNullWhen(true)] out RsiClickMapData? map)
    {
        if (!rsi.TryGetState(state, out var known))
            return _rsiMaps.TryGetValue(rsi, out map);

        return _madeMaps.TryGetValue(known, out map) || _rsiMaps.TryGetValue(known.RSI, out map);
    }

    /// <summary>Takes the click map of a sprite made from a picture in memory.</summary>
    public void Note(RSI rsi, Image<Rgba32> sheet, Dictionary<RSI.StateId, Vector2i[][]> offsets)
    {
        var map = new RsiClickMapData(ClickMap.FromImage(sheet, Threshold), offsets);
        var states = _madeStates[rsi] = rsi.ToList();
        foreach (var state in states)
        {
            _madeMaps[state] = map;
        }
    }

    /// <summary>Drops the click map of an RSI that is no longer drawn, such as an evicted custom body.</summary>
    public void Forget(RSI rsi)
    {
        var made = _madeStates.Remove(rsi, out var states);
        foreach (var state in states ?? new List<RSI.State>())
        {
            _madeMaps.Remove(state);
        }

        if (!_rsiMaps.Remove(rsi) && !made)
            return;

        foreach (var key in _opaqueFrames.Keys)
        {
            if (key.Item1 == rsi)
                _opaqueFrames.Remove(key);
        }
    }
}