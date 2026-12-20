using Content.Shared._WG.MentorHelp;

namespace Content.Client._WG.MentorHelp;

/// <summary>Asks the server for pages of the History tab and the conversations in it, and passes on what comes back.</summary>
public sealed class WGClientMentorHelpHistorySystem : EntitySystem
{
    public event Action<WGMentorHelpHistoryEvent>? PageReceived;
    public event Action<WGMentorHelpHistoryTranscriptEvent>? TranscriptReceived;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGMentorHelpHistoryEvent>(ev => PageReceived?.Invoke(ev));
        SubscribeNetworkEvent<WGMentorHelpHistoryTranscriptEvent>(ev => TranscriptReceived?.Invoke(ev));
    }

    /// <summary>Asks for the tickets matching a search, below a ticket number for the next page or from the top with 0.</summary>
    public void Search(string search, int before)
    {
        RaiseNetworkEvent(new WGMentorHelpHistoryRequest { Search = search, Before = before });
    }

    public void RequestTranscript(int id)
    {
        RaiseNetworkEvent(new WGMentorHelpHistoryTranscriptRequest { Id = id });
    }
}
