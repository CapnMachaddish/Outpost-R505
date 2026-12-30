using Content.Server.Chat.Managers;
using Content.Shared.Chat;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Ghost;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Pointing.EntitySystems;

internal sealed partial class PointingSystem
{
    /// <summary>Least time between two lines in chat from the same pointer.</summary>
    public static readonly TimeSpan WgChatGap = TimeSpan.FromSeconds(2);

    /// <summary>Least time before a pointer's last line is written again.</summary>
    public static readonly TimeSpan WgChatRepeat = TimeSpan.FromSeconds(15);

    [Dependency] private IChatManager _wgChat = default!;

    /// <summary>What each pointer last had written in chat, and when.</summary>
    private readonly Dictionary<EntityUid, (string Line, TimeSpan At)> _wgLines = new();

    /// <summary>Whether a pointing line goes to chat now, and if so counts it: not too soon, and not the same one again.</summary>
    public bool WgTryCountLine(EntityUid pointer, string line)
    {
        var now = _gameTiming.CurTime;
        if (_wgLines.TryGetValue(pointer, out var last)
            && (now < last.At + WgChatGap || last.Line == line && now < last.At + WgChatRepeat))
            return false;

        foreach (var (uid, old) in _wgLines)
        {
            if (now >= old.At + WgChatRepeat)
                _wgLines.Remove(uid);
        }

        _wgLines[pointer] = (line, now);
        return true;
    }

    /// <summary>Whether a viewer gets a pointer's lines in chat: the pointer, a ghost, or anyone with a view of the pointer.</summary>
    private bool WgSeesPointer(EntityUid pointer, EntityUid viewer)
    {
        return viewer == pointer || HasComp<GhostComponent>(viewer)
            || !(TryComp<BlindableComponent>(viewer, out var blindable) && blindable.IsBlind)
            && _examine.InRangeUnOccluded(viewer, pointer, PointingRange);
    }

    /// <summary>Writes a pointing line to a viewer's emotes channel. It names no source, so no speech bubble goes over the popup.</summary>
    private void WgWriteToChat(ICommonSession viewer, string line)
    {
        _wgChat.ChatMessageToOne(ChatChannel.Emotes, line, $"[italic]{FormattedMessage.EscapeText(line)}[/italic]",
            EntityUid.Invalid, false, viewer.Channel);
    }
}
