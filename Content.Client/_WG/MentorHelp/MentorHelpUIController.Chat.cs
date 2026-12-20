using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.MentorHelp;
using Content.Shared.Chat;
using Robust.Shared.Utility;

namespace Content.Client._WG.MentorHelp;

/// <summary>Chat lines for new questions and replies, each with a link that opens the window on the question.</summary>
public sealed partial class MentorHelpUIController
{
    /// <summary>How much of a message its chat line quotes.</summary>
    private const int ChatQuoteLength = 120;

    /// <summary>A question or message this responder was alerted to, in Mentor Chat.</summary>
    private void ChatQueueLine(MentorHelpTicketView ticket)
    {
        if (_window is { } window && window.ShowsTicket(ticket.Id) || ticket.Lines.LastOrDefault() is not { } line)
            return;

        // The asker's lines go by the name this reader may see; a Mentor's, Staff's or the system's by their own.
        var sender = line.Role == MentorSenderRole.Player ? ticket.Asker : line.Sender;
        var key = sender.Length == 0 ? "wg-mhelp-chat-notice"
            : ticket.Lines.Count == 1 ? "wg-mhelp-chat-new"
            : "wg-mhelp-chat-message";
        WriteChat(ChatChannel.MentorChat, ticket.Id,
            Loc.GetString(key, ("id", ticket.Id), ("sender", sender), ("message", Quote(line.Text))));
    }

    /// <summary>A reply in this player's own question, in the Server channel, which every player has.</summary>
    private void ChatOwnLine()
    {
        if (_window is { ShowsAsk: true } || _help?.Own is not { } own || own.Lines.LastOrDefault(l => !l.Own) is not { } line)
            return;

        WriteChat(ChatChannel.Server, own.Id, Loc.GetString("wg-mhelp-chat-reply", ("message", Quote(line.Text))));
    }

    /// <summary>Opens the window on a question: the Ask tab for this player's own, else the queue with it selected.</summary>
    public void OpenTicket(int ticket)
    {
        if (_window == null)
            Open();
        else
            _window.MoveToFront();

        if (_window == null)
            return;

        if (_help?.Own?.Id == ticket || _help is not { Responder: true })
            _window.ShowAskTab();
        else if (!_window.ShowTicket(ticket))
            _window.ShowNotice(Loc.GetString("wg-mhelp-chat-link-gone", ("id", ticket)));
    }

    private void WriteChat(ChatChannel channel, int ticket, string text)
    {
        var wrapped = Loc.GetString("wg-mhelp-chat-wrapped",
            ("color", ChatChannelExtensions.MentorColor.ToHex()),
            ("text", FormattedMessage.EscapeText(text)),
            ("id", ticket.ToString()));
        var message = new ChatMessage(channel, text, wrapped, NetEntity.Invalid, null);
        UIManager.GetUIController<ChatUIController>().ProcessChatMessage(message, speechBubble: false);
    }

    /// <summary>The start of a message on one line.</summary>
    private string Quote(string text)
    {
        var line = MentorGuideLinks.PlainText(text, _prototypes).Replace('\n', ' ').Replace('\r', ' ').Trim();
        return line.Length <= ChatQuoteLength ? line : $"{line[..ChatQuoteLength].TrimEnd()}…";
    }
}
