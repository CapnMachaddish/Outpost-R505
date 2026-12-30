using System.Threading.Tasks;
using Content.Server.Discord;
using Content.Shared._WG.MentorHelp;
using Robust.Shared.Configuration;

namespace Content.Server._WG.MentorHelp;

/// <summary>
/// Copies Mentor Help ticket lines to the mentors' Discord channel through <c>wg.mentor.discord_webhook</c>. One way,
/// no pings; the asker appears by character name only.
/// </summary>
public sealed partial class WGMentorHelpDiscordSystem : EntitySystem
{
    private const int MaxContentLength = 2000;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private DiscordWebhook _discord = default!;

    private string _url = string.Empty;
    private WebhookIdentifier? _identifier;

    /// <summary>Lines waiting for Discord at most; more are dropped until the queue drains.</summary>
    private const int MaxQueued = 50;

    // Lines go out one after another, so a ticket reads in order.
    private Task _sending = Task.CompletedTask;
    private int _queued;
    private int _dropped;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, MentorHelpCVars.DiscordWebhook, url =>
        {
            _url = url;
            _identifier = null;
        }, true);
    }

    // Spoiler-safe tickets stay out of the channel entirely: mentors in the round can read it.
    public void Opened(MentorTicket ticket)
    {
        if (ticket.Secret)
            return;

        var topic = ticket.Topic != null ? Loc.GetString($"wg-mhelp-topic-{ticket.Topic}") : Loc.GetString("wg-mhelp-topic-other");
        Send(Loc.GetString("wg-mhelp-discord-opened",
            ("ticket", ticket.Id), ("character", Code(ticket.CharacterName)), ("topic", topic)));
    }

    public void Line(MentorTicket ticket, MentorTicketLine line)
    {
        if (line.RespondersOnly || ticket.Secret)
            return;

        var sender = line.Role == MentorSenderRole.Player ? ticket.CharacterName : line.SenderName;
        Send(Loc.GetString("wg-mhelp-discord-line", ("ticket", ticket.Id), ("sender", Code(sender)), ("message", Code(line.Text))));
    }

    public void Closed(MentorTicket ticket)
    {
        if (ticket.Secret)
            return;

        var reason = ticket.CloseReason is { } r ? Loc.GetString($"wg-mhelp-close-reason-{r.ToString().ToLowerInvariant()}") : string.Empty;
        Send(Loc.GetString("wg-mhelp-discord-closed", ("ticket", ticket.Id), ("reason", reason)));
    }

    /// <summary>
    /// What players and mentors wrote, as inline code: Discord shows it as typed, so markdown, masked links and
    /// invites don't work in it.
    /// </summary>
    private static string Code(string text)
    {
        var plain = text.Replace('`', '\'');
        return string.IsNullOrWhiteSpace(plain) ? plain : $"`{plain}`";
    }

    private void Send(string text)
    {
        if (string.IsNullOrWhiteSpace(_url))
            return;

        // Lines go out one at a time; a burst past what Discord takes is dropped here rather than queued for ever.
        if (_queued >= MaxQueued)
        {
            if (_dropped++ == 0)
                Log.Warning("Mentor Help lines are coming faster than Discord takes them; dropping some");
            return;
        }

        _queued++;
        var url = _url;
        var previous = _sending;
        _sending = SendAsync(previous, url, text);
    }

    private async Task SendAsync(Task previous, string url, string text)
    {
        try
        {
            await previous;
            if (_identifier == null)
            {
                if (await _discord.GetWebhook(url) is not { } data || url != _url)
                    return;

                _identifier = data.ToIdentifier();
            }

            await _discord.CreateMessage(_identifier.Value, new WebhookPayload
            {
                Content = text.Length <= MaxContentLength ? text : text[..MaxContentLength],
            });
        }
        catch (Exception e)
        {
            Log.Error($"Failed to copy Mentor Help to Discord: {e}");
        }
        finally
        {
            if (--_queued == 0)
                _dropped = 0;
        }
    }
}
