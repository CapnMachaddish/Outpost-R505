using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.BodyRig;
using Content.Shared.Chat;
using Robust.Client.UserInterface;

namespace Content.Client._WG.BodyRig;

// Who talks is read from what this client hears, so nothing is sent for it. A line plays the talk for as long as it
// would take to say, and one heard while another is still said plays after it, up to the most a line takes.
public sealed partial class BodyRigSystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    /// <summary>Seconds of talking for each letter of a line, and the least and most a line takes.</summary>
    private const float TalkPerLetter = 0.06f;

    private const float ShortestTalk = 0.8f;
    private const float LongestTalk = 5f;

    /// <summary>Until when each humanoid with a custom body that was heard speaking talks.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _talking = new();

    private void InitializeTalk()
    {
        _ui.GetUIController<ChatUIController>().MessageAdded += OnHeard;
    }

    private void ShutdownTalk()
    {
        _ui.GetUIController<ChatUIController>().MessageAdded -= OnHeard;
        _talking.Clear();
    }

    /// <summary>Has a humanoid heard speaking aloud talk while it is said.</summary>
    private void OnHeard(ChatMessage message)
    {
        if (message.Channel is not (ChatChannel.Local or ChatChannel.Whisper)
            || GetEntity(message.SenderEntity) is not { Valid: true } uid
            || !_worn.TryGetValue(uid, out var worn)
            || worn.Variant.Rig.Animation(BodyRigTrigger.Talk) == null)
            return;

        var now = _timing.CurTime;
        var from = _talking.TryGetValue(uid, out var until) && until > now ? until : now;
        var seconds = Math.Clamp(message.Message.Length * TalkPerLetter, ShortestTalk, LongestTalk);
        var end = from + TimeSpan.FromSeconds(seconds);
        var latest = now + TimeSpan.FromSeconds(LongestTalk);
        _talking[uid] = end < latest ? end : latest;
    }

    /// <summary>Whether a humanoid is still saying what it was heard saying.</summary>
    private bool IsTalking(EntityUid uid)
    {
        if (!_talking.TryGetValue(uid, out var until))
            return false;

        if (until > _timing.CurTime)
            return true;

        _talking.Remove(uid);
        return false;
    }
}
