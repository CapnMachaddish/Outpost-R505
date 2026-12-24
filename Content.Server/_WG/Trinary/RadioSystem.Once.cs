using Content.Shared.Chat;
using Robust.Shared.Network;

namespace Content.Server.Radio.EntitySystems;

public sealed partial class RadioSystem
{
    /// <summary>The players who have been sent the line that is going out now.</summary>
    private readonly HashSet<NetUserId> _wgToldLine = new();

    private ChatMessage? _wgLine;

    /// <summary>
    /// Whether a player still has to be sent this line. False the second time, for someone who has the same channel in
    /// their headset and in their body.
    /// </summary>
    public bool WgFirstTime(ChatMessage line, NetUserId player)
    {
        if (!ReferenceEquals(line, _wgLine))
        {
            _wgLine = line;
            _wgToldLine.Clear();
        }

        return _wgToldLine.Add(player);
    }
}
