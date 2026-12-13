using Robust.Client.Graphics;

namespace Content.Client.Clickable;

internal sealed partial class ClickMapManager
{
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
