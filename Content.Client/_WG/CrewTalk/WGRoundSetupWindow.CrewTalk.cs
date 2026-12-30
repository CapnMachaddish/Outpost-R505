using System.Linq;
using Content.Client._WG.CrewTalk;
using Content.Shared._WG.RoundSetup;
using Robust.Client.UserInterface;

namespace Content.Client._WG.RoundSetup;

// Messages between a crew's host and players who may join; see Content.Client/_WG/CrewTalk.
public sealed partial class WGRoundSetupWindow
{
    private void InitializeCrewTalk()
    {
        var talks = _entities.System<WGCrewTalkClientSystem>();
        talks.Changed += OnCrewTalkChanged;
        OnClose += () => talks.Changed -= OnCrewTalkChanged;
    }

    /// <summary>The host's list of messages follows what comes in, once nothing is being typed.</summary>
    private void OnCrewTalkChanged()
    {
        if (_state?.OwnLobby != null && _view == SetupView.MyLobby && _lobbyPage == LobbyPage.Admission)
            _deferredRefresh = true;
    }

    /// <summary>A button that opens a private exchange with the crew's host, for a player who could join.</summary>
    private void AddMessageHost(Control content, WGRoundSetupState state, WGRoundSetupLobby lobby)
    {
        if (state.OwnLobby != null || lobby.Access == WGLobbyAccess.Closed || lobby.Started && !lobby.AllowLateJoin ||
            !state.CanJoin && !(state.CanJoinLive && lobby.LiveJoin))
            return;

        var button = Button("message-host", () => _entities.System<WGCrewTalkClientSystem>()
            .Ask(lobby.Id, LobbyTitle(lobby), lobby.Portrait?.Name ?? lobby.HostName));
        button.Name = "RoundSetupMessageHost";
        button.ToolTip = Text("message-host-help");
        content.AddChild(button);
    }

    /// <summary>The players who have written to the host about this crew.</summary>
    private void BuildCrewTalks(WGRoundSetupLobby lobby)
    {
        var talks = _entities.System<WGCrewTalkClientSystem>();
        var asking = talks.TalksAsHost(lobby.Id).OrderByDescending(talk => talk.Unread > 0).ThenBy(talk => talk.Other).ToArray();
        if (asking.Length == 0)
            return;

        var content = Column(6);
        content.AddChild(Heading("messages"));
        foreach (var talk in asking)
        {
            var open = new Robust.Client.UserInterface.Controls.Button
            {
                Text = Text(talk.Unread > 0 ? "message-open-unread" : "message-open", ("name", talk.Other), ("count", talk.Unread)),
                HorizontalExpand = true,
            };
            open.OnPressed += _ => talks.Open(talk.Crew, talk.Guest);
            content.AddChild(open);
        }

        _body.AddChild(Panel(content));
    }
}
