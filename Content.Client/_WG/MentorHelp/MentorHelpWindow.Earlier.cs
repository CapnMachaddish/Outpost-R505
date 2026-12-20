using System.Linq;
using Content.Shared._WG.MentorHelp;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// The asker's earlier questions this round, under the current question's chat or the form: one collapsed row each,
/// opening to its conversation, read-only.
/// </summary>
public sealed partial class MentorHelpWindow
{
    private static readonly Color StaffSenderColor = Color.FromHex("#ff8c8c");
    private static readonly Color SenderColor = Color.FromHex("#9fc3ff");

    private readonly BoxContainer _earlierBox = Column();
    private readonly BoxContainer _earlierList = Column();

    /// <summary>The earlier questions opened, by id, kept while their rows are rebuilt.</summary>
    private readonly HashSet<int> _earlierOpen = new();

    private string? _earlierKey;

    private Control BuildEarlier()
    {
        // Under the chat it takes a smaller share of the page than the question; under the form, the rest of it.
        _earlierBox.VerticalExpand = true;
        _earlierBox.SizeFlagsStretchRatio = 0.4f;
        _earlierBox.Visible = false;
        _earlierBox.AddChild(Heading("wg-mhelp-earlier"));

        _earlierList.HorizontalExpand = true;
        _earlierBox.AddChild(new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            MinHeight = 60,
            Children = { _earlierList },
        });
        return _earlierBox;
    }

    private void UpdateEarlier()
    {
        var history = _state.History;
        _earlierBox.Visible = history.Count > 0;
        _earlierOpen.RemoveWhere(id => history.All(t => t.Id != id));

        var key = string.Join("|", history.Select(t => $"{t.Id}:{t.Lines.Count}:{t.CloseReason}"));
        if (key == _earlierKey)
            return;

        _earlierKey = key;
        _earlierList.RemoveAllChildren();
        foreach (var ticket in history)
        {
            _earlierList.AddChild(EarlierRow(ticket));
        }
    }

    private Control EarlierRow(MentorHelpPlayerTicket ticket)
    {
        var closed = ticket.ClosedAt ?? (ticket.Lines.Count > 0 ? ticket.Lines[^1].SentAt : DateTime.UtcNow);
        var text = Loc.GetString("wg-mhelp-earlier-row",
            ("id", ticket.Id),
            ("state", StateName(ticket.Status, ticket.CloseReason)),
            ("topic", Loc.GetString($"wg-mhelp-topic-{ticket.Topic ?? "other"}")),
            ("time", closed.ToLocalTime().ToShortTimeString()));

        var open = _earlierOpen.Contains(ticket.Id);
        var toggle = new Button
        {
            Text = text,
            ToolTip = text,
            ToggleMode = true,
            Pressed = open,
            ClipText = true,
            HorizontalExpand = true,
        };

        // The conversation is built the first time it opens.
        var conversation = Column();
        conversation.Margin = new Thickness(8, 2, 4, 6);
        conversation.Visible = open;
        if (open)
            FillEarlier(conversation, ticket);

        toggle.OnToggled += args =>
        {
            if (args.Pressed)
            {
                _earlierOpen.Add(ticket.Id);
                if (conversation.ChildCount == 0)
                    FillEarlier(conversation, ticket);
            }
            else
            {
                _earlierOpen.Remove(ticket.Id);
            }

            conversation.Visible = args.Pressed;
        };

        var row = Column();
        row.AddChild(toggle);
        row.AddChild(conversation);
        return row;
    }

    private void FillEarlier(BoxContainer conversation, MentorHelpPlayerTicket ticket)
    {
        foreach (var line in ticket.Lines)
        {
            var notice = line.Role == MentorSenderRole.System;
            if (!notice && line.Sender.Length > 0)
            {
                conversation.AddChild(new Label
                {
                    Text = line.Sender,
                    StyleClasses = { "LabelSubText" },
                    FontColorOverride = line.Role == MentorSenderRole.Staff ? StaffSenderColor : SenderColor,
                    ClipText = true,
                });
            }

            var message = new FormattedMessage();
            MentorGuideLinks.AddText(message, line.Text, _prototypes);
            var label = new RichTextLabel();
            label.SetMessage(message, MentorGuideLinks.LineTags, notice ? Color.Gray : (Color?) null);
            conversation.AddChild(label);
        }
    }
}
