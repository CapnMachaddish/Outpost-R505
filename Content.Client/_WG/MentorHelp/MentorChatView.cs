using System.Numerics;
using Content.Client._WG.AHelpTickets;
using Content.Shared._WG.MentorHelp;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// One Mentor Help conversation as message bubbles, in the staff ticket panel's style: the reader's side on the right
/// (their own lines brighter), the other side on the left, notices in the middle, and a bar under it saying who is
/// typing. Lines added to the same question are appended, so reading back up isn't interrupted.
/// </summary>
public sealed class MentorChatView : BoxContainer
{
    private static readonly Color OwnColor = Color.FromHex("#22344d");
    private static readonly Color SameSideColor = Color.FromHex("#2a2d36");
    private static readonly Color OtherColor = Color.FromHex("#30303a");

    private readonly IPrototypeManager _prototypes;
    private readonly ScrollContainer _scroll;
    private readonly BoxContainer _lines;
    private readonly Label _typing;

    /// <summary>Whether the reader is the asker, whose lines go on the right; otherwise Mentors' and Staff's do.</summary>
    private readonly bool _readerIsAsker;

    private int? _ticket;
    private int _shown;
    private string? _lastText;

    /// <summary>Frames left in which to keep the view at the bottom, while layout catches up with a new line.</summary>
    private int _stickFrames;

    public MentorChatView(bool readerIsAsker)
    {
        _readerIsAsker = readerIsAsker;
        _prototypes = IoCManager.Resolve<IPrototypeManager>();
        Orientation = LayoutOrientation.Vertical;
        VerticalExpand = true;
        HorizontalExpand = true;

        _lines = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 6,
            Margin = new Thickness(4),
        };
        _scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, ReserveScrollbarSpace = true };
        _scroll.AddChild(_lines);

        AddChild(new PanelContainer
        {
            VerticalExpand = true,
            PanelOverride = new StyleBoxFlat { BackgroundColor = Color.FromHex("#1b1b22") },
            Children = { _scroll },
        });

        _typing = new Label { StyleClasses = { "LabelSubText" }, ClipText = true, HorizontalExpand = true };
        AddChild(new PanelContainer
        {
            HorizontalExpand = true,
            MinHeight = 20,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#14141a"),
                BorderColor = Color.FromHex("#2c2c36"),
                BorderThickness = new Thickness(0, 1, 0, 1),
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 8,
                ContentMarginTopOverride = 2,
                ContentMarginBottomOverride = 2,
            },
            Children = { _typing },
        });
    }

    /// <summary>Shows a question's lines; the same question's new lines are added at the bottom.</summary>
    public void SetLines(int ticket, IReadOnlyList<MentorHelpLine> lines)
    {
        // Another question, or lines that no longer extend what is shown: start again from the top of the list.
        var extends = ticket == _ticket && lines.Count >= _shown && (_shown == 0 || lines[_shown - 1].Text == _lastText);
        if (!extends)
        {
            _lines.RemoveAllChildren();
            _shown = 0;
            _ticket = ticket;
            _stickFrames = 2;
        }

        if (lines.Count == _shown)
            return;

        var atBottom = _scroll.GetScrollValue().Y >= _lines.Size.Y - _scroll.Size.Y - 8;
        for (var i = _shown; i < lines.Count; i++)
        {
            _lines.AddChild(Bubble(lines[i]));
            if (lines[i].Own)
                atBottom = true;
        }

        _shown = lines.Count;
        _lastText = lines[^1].Text;
        if (atBottom)
            _stickFrames = 2;
    }

    /// <summary>Who is typing, as the reader may name them; empty clears the bar.</summary>
    public void SetTyping(IReadOnlyCollection<string> names)
    {
        _typing.Text = names.Count == 0
            ? string.Empty
            : Loc.GetString("bwoink-system-typing-indicator", ("players", string.Join(", ", names)), ("count", names.Count));
    }

    /// <summary>Forgets the question shown, so the next one starts empty.</summary>
    public void Clear()
    {
        _lines.RemoveAllChildren();
        _ticket = null;
        _shown = 0;
        _lastText = null;
        _typing.Text = string.Empty;
    }

    private Control Bubble(MentorHelpLine line)
    {
        var notice = line.Role == MentorSenderRole.System;
        var askerSide = line.Role == MentorSenderRole.Player;
        var side = notice
            ? WGChatBubbleSide.Center
            : askerSide == _readerIsAsker ? WGChatBubbleSide.Right : WGChatBubbleSide.Left;
        var color = notice
            ? Color.Transparent
            : line.Own ? OwnColor : side == WGChatBubbleSide.Right ? SameSideColor : OtherColor;

        var body = new BoxContainer { Orientation = LayoutOrientation.Vertical };
        if (!notice && line.Sender.Length > 0)
        {
            body.AddChild(new Label
            {
                Text = line.Sender,
                StyleClasses = { "LabelSubText" },
                FontColorOverride = line.Role == MentorSenderRole.Staff ? Color.FromHex("#ff8c8c") : Color.FromHex("#9fc3ff"),
                ClipText = true,
            });
        }

        var message = new FormattedMessage();
        MentorGuideLinks.AddText(message, line.Text, _prototypes);
        var text = new RichTextLabel();
        text.SetMessage(message, MentorGuideLinks.LineTags, notice ? Color.Gray : (Color?) null);
        body.AddChild(text);
        body.AddChild(new Label
        {
            Text = line.SentAt.ToLocalTime().ToShortTimeString(),
            StyleClasses = { "LabelSubText" },
            HorizontalAlignment = side == WGChatBubbleSide.Left ? HAlignment.Left : HAlignment.Right,
        });

        var bubble = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = color,
                BorderColor = notice ? Color.FromHex("#55555f") : color,
                BorderThickness = notice ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 8,
                ContentMarginTopOverride = 4,
                ContentMarginBottomOverride = 2,
            },
            Children = { body },
        };

        return new WGChatBubbleRow(side, bubble);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_stickFrames <= 0)
            return;

        _stickFrames--;
        _scroll.SetScrollValue(new Vector2(0, float.MaxValue));
    }
}
