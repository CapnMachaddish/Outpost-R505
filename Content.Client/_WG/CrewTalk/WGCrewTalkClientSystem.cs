using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.CrewTalk;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Robust.Client.UserInterface;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Client._WG.CrewTalk;

/// <summary>Keeps this round's exchanges about crews, with a window for each and a chat line for what comes in unseen.</summary>
public sealed partial class WGCrewTalkClientSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly Dictionary<(int Crew, NetUserId? Guest), Talk> _talks = new();
    private readonly Dictionary<(int Crew, NetUserId? Guest), WGCrewTalkWindow> _windows = new();

    /// <summary>A line came in, or an exchange was opened or read.</summary>
    public event Action? Changed;

    /// <summary>One exchange as this player sees it. <see cref="Guest"/> is null when this player is the one asking.</summary>
    public sealed class Talk(int crew, NetUserId? guest)
    {
        public readonly int Crew = crew;
        public readonly NetUserId? Guest = guest;
        public string CrewName = string.Empty;
        public string Other = string.Empty;
        public readonly List<(bool Own, string Text)> Lines = new();
        public int Unread;
        public bool Stopped;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGCrewTalkLineEvent>(OnLine);
        SubscribeNetworkEvent<WGCrewTalkRefusedEvent>(OnRefused);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Clear());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Clear();
    }

    private void Clear()
    {
        foreach (var window in _windows.Values.ToArray())
        {
            window.Close();
        }

        _windows.Clear();
        _talks.Clear();
        Changed?.Invoke();
    }

    /// <summary>What players have written to this player about a crew they lead.</summary>
    public IEnumerable<Talk> TalksAsHost(int crew) => _talks.Values.Where(talk => talk.Crew == crew && talk.Guest != null);

    /// <summary>Opens the exchange with a crew's host.</summary>
    public void Ask(int crew, string crewName, string host)
    {
        var talk = Ensure(crew, null);
        talk.CrewName = crewName;
        talk.Other = host;
        Open(crew, null);
    }

    /// <summary>Opens an exchange that has been started. One from an earlier round is gone.</summary>
    public void Open(int crew, NetUserId? guest)
    {
        var key = (crew, guest);
        if (!_talks.TryGetValue(key, out var talk))
            return;

        talk.Unread = 0;
        if (_windows.TryGetValue(key, out var open))
        {
            open.MoveToFront();
        }
        else
        {
            var window = new WGCrewTalkWindow(talk);
            window.Sent += text => RaiseNetworkEvent(new WGCrewTalkSendEvent(crew, guest, text));
            window.StopPressed += () => Stop(talk);
            window.OnClose += () => _windows.Remove(key);
            _windows[key] = window;
            window.OpenCentered();
        }

        Changed?.Invoke();
    }

    private void Stop(Talk talk)
    {
        if (talk.Guest is not { } guest)
            return;

        talk.Stopped = true;
        RaiseNetworkEvent(new WGCrewTalkStopEvent(talk.Crew, guest));
        if (_windows.TryGetValue((talk.Crew, talk.Guest), out var window))
            window.Refresh();
        Changed?.Invoke();
    }

    private Talk Ensure(int crew, NetUserId? guest)
    {
        if (!_talks.TryGetValue((crew, guest), out var talk))
            _talks[(crew, guest)] = talk = new Talk(crew, guest);
        return talk;
    }

    private void OnLine(WGCrewTalkLineEvent msg)
    {
        var talk = Ensure(msg.Crew, msg.Guest);
        talk.CrewName = msg.CrewName;
        talk.Other = msg.Other;
        talk.Lines.Add((msg.Own, msg.Text));

        if (_windows.TryGetValue((msg.Crew, msg.Guest), out var window))
        {
            window.Refresh();
        }
        else if (!msg.Own)
        {
            talk.Unread++;
            WriteChat(msg);
        }

        Changed?.Invoke();
    }

    private void OnRefused(WGCrewTalkRefusedEvent msg)
    {
        if (_windows.TryGetValue((msg.Crew, msg.Guest), out var window))
            window.ShowRefusal(msg.Reason, msg.Text);
    }

    private void WriteChat(WGCrewTalkLineEvent msg)
    {
        var text = Loc.GetString(msg.Guest == null ? "wg-crew-talk-chat-answer" : "wg-crew-talk-chat-question",
            ("name", msg.Other), ("crew", msg.CrewName), ("message", msg.Text));
        var wrapped = Loc.GetString("wg-crew-talk-chat-wrapped", ("text", FormattedMessage.EscapeText(text)),
            ("link", WGCrewTalkLinkTag.Format(msg.Crew, msg.Guest)));
        _ui.GetUIController<ChatUIController>()
            .ProcessChatMessage(new ChatMessage(ChatChannel.Server, text, wrapped, NetEntity.Invalid, null), speechBubble: false);
    }
}
