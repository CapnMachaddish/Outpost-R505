using System.Diagnostics.CodeAnalysis;
using Robust.Client.Graphics;

namespace Content.Client.Clickable;

internal sealed partial class ClickMapManager
{
    /// <summary>The click map that has a state of an RSI. The frames of a custom body share states of the standing one's RSI, which has theirs.</summary>
    private bool TryGetClickMap(RSI rsi, RSI.StateId state, [NotNullWhen(true)] out RsiClickMapData? map)
    {
        return _rsiMaps.TryGetValue(rsi.TryGetState(state, out var known) ? known.RSI : rsi, out map);
    }

    /// <summary>Drops the click map of an RSI that is no longer drawn, such as an evicted custom body.</summary>
    public void Forget(RSI rsi)
    {
        if (!_rsiMaps.Remove(rsi))
            return;

        foreach (var key in _opaqueFrames.Keys)
        {
            if (key.Item1 == rsi)
                _opaqueFrames.Remove(key);
        }
    }
}
