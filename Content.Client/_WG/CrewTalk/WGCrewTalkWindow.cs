using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.CrewTalk;
using Content.Shared._WG.RoundSetup;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client._WG.CrewTalk;

/// <summary>One private exchange between a crew's host and a player who may join.</summary>
public sealed class WGCrewTalkWindow : DefaultWindow
{
    private readonly WGCrewTalkClientSystem.Talk _talk;
    private readonly OutputPanel _log;
    private readonly RichTextLabel _notice;
    private readonly LineEdit _input;
    private readonly Button _send;
    private readonly WGWarnButton? _stop;

    /// <summary>How many of the exchange's lines the log has.</summary>
    private int _shown;

    /// <summary>The player sent a message.</summary>
    public event Action<string>? Sent;

    /// <summary>The host wants no more messages from this player.</summary>
    public event Action? StopPressed;

    /// <summary>The box the message is typed in, for tests.</summary>
    public LineEdit Input => _input;

    /// <summary>The lines shown, for tests.</summary>
    public OutputPanel Lines => _log;

    public WGCrewTalkWindow(WGCrewTalkClientSystem.Talk talk)
    {
        _talk = talk;
        MinSize = new Vector2(360, 260);
        SetSize = new Vector2(440, 340);

        _log = new OutputPanel { VerticalExpand = true, HorizontalExpand = true };
        _notice = new RichTextLabel { Visible = false, HorizontalExpand = true };
        _input = new LineEdit
        {
            PlaceHolder = Loc.GetString("wg-crew-talk-placeholder"),
            HorizontalExpand = true,
            IsValid = text => text.Length <= WGRoundSetupPolicy.MaximumPostingLength,
        };
        _input.OnTextEntered += _ => Submit();
        _send = new Button { Text = Loc.GetString("wg-crew-talk-send") };
        _send.OnPressed += _ => Submit();

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Children = { _input, _send },
        };
        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(6),
            Children = { _log, _notice, row },
        };

        if (talk.Guest != null)
        {
            _stop = new WGWarnButton
            {
                Text = Loc.GetString("wg-crew-talk-stop"),
                Warning = Loc.GetString("wg-crew-talk-stop-warning"),
                HorizontalAlignment = HAlignment.Right,
            };
            _stop.OnConfirmed += _ => StopPressed?.Invoke();
            body.AddChild(_stop);
        }

        Contents.AddChild(body);
        Refresh();
    }

    protected override void Opened()
    {
        base.Opened();
        _input.GrabKeyboardFocus();
    }

    /// <summary>Shows the exchange as it is now. New lines are added to the log, which keeps the place of a reader who scrolled up.</summary>
    public void Refresh()
    {
        Title = Loc.GetString("wg-crew-talk-title", ("name", _talk.Other), ("crew", _talk.CrewName));
        _notice.Visible = false;
        // Nothing shown yet, or only the note that there is nothing.
        if (_shown == 0)
            _log.Clear();
        if (_talk.Lines.Count == 0)
            _log.AddMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-crew-talk-empty", ("name", _talk.Other))));

        for (; _shown < _talk.Lines.Count; _shown++)
        {
            var (own, text) = _talk.Lines[_shown];
            var name = own ? Loc.GetString("wg-crew-talk-you") : _talk.Other;
            _log.AddMessage(FormattedMessage.FromMarkupPermissive(Loc.GetString("wg-crew-talk-line",
                ("color", own ? "#9FB4C7" : "#7FD3C4"), ("name", FormattedMessage.EscapeText(name)), ("message", FormattedMessage.EscapeText(text)))));
        }

        _input.Editable = !_talk.Stopped;
        _send.Disabled = _talk.Stopped;
        if (_stop != null)
            _stop.Disabled = _talk.Stopped;
        if (_talk.Stopped)
            ShowNotice(Loc.GetString("wg-crew-talk-stopped"));
    }

    /// <summary>Says why a message didn't go through and gives its text back, unless something new is typed.</summary>
    public void ShowRefusal(WGCrewTalkRefusal reason, string text)
    {
        if (_input.Text.Length == 0)
            _input.SetText(text);
        ShowNotice(Loc.GetString($"wg-crew-talk-refused-{reason.ToString().ToLowerInvariant()}"));
    }

    private void ShowNotice(string text)
    {
        _notice.SetMessage(FormattedMessage.FromUnformatted(text), defaultColor: Color.FromHex("#E8B768"));
        _notice.Visible = true;
    }

    private void Submit()
    {
        var text = _input.Text.Trim();
        if (text.Length == 0 || _talk.Stopped)
            return;

        _notice.Visible = false;
        _input.Clear();
        Sent?.Invoke(text);
    }
}
