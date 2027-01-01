using Content.Shared._WG.ChatLimits;

namespace Content.Client.UserInterface.Systems.Chat;

public sealed partial class ChatUIController
{
    /// <summary>The longest one message holds back its speaker's next bubble, in seconds.</summary>
    private const float WgMaxBubbleDelay = 2f;

    /// <summary>How far past the cap the history may grow before it is trimmed, so trimming isn't done per message.</summary>
    private const int WgHistorySlack = 200;

    /// <summary>Drops the oldest messages once the history is well past its cap.</summary>
    private void WgTrimHistory()
    {
        var cap = Math.Max(_config.GetCVar(WGChatLimitCVars.HistoryMax), 100);
        if (History.Count > cap + WgHistorySlack)
            History.RemoveRange(0, History.Count - cap);
    }
}
