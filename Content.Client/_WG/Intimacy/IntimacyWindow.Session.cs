using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;
using Content.Shared._WG.Intimacy;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Intimacy;

internal sealed partial class IntimacyWindow
{
    private bool _changing;
    private readonly Queue<string> _history = new();

    private static string PoseLabel(PairPose pose) => Loc.GetString($"wg-intimacy-pair-{pose}");

    private void SwitchBrowser(bool open)
    {
        _changing = open;
        _page = Page.Actions;
        ClearFilters();
        _scroll.SetScrollValue(System.Numerics.Vector2.Zero);
        RenderSession(_view!);
    }

    private static readonly Color Lilac = Color.FromHex("#D4A6FF");

    /// <summary>Use the viewer's names for both the preview and the confirmed interaction.</summary>
    private static string Describe(IntimacyView view, string key, bool partnerLeads = false)
    {
        var actor = partnerLeads ? view.Partner : view.Viewer;
        var target = partnerLeads ? view.Viewer : view.Partner;
        return Describe(key, actor, target, view.Solo);
    }

    private static string Describe(string key, string actor, string target, bool solo) =>
        Loc.GetString(key, ("actor", actor),
            ("target", solo ? Loc.GetString("wg-intimacy-self-target") : target),
            ("whose", solo ? Loc.GetString("wg-intimacy-own") : Loc.GetString("wg-intimacy-possessive", ("name", target))));

    /// <summary>The action, and how it feels at this pace and intensity.</summary>
    private static string ActionLine(IntimacyView view, IntimacyActionPrototype action, InteractionPace pace,
        InteractionIntensity intensity, bool partnerLeads = false)
    {
        var line = Describe(view, $"wg-intimacy-describe-{action.ID}", partnerLeads);
        return action.Manner(pace, intensity) is { } manner ? line + " " + Loc.GetString(manner) : line;
    }

    /// <summary>Only server-confirmed transitions have a notice. Periodic views never repeat the line.</summary>
    private string? Narrative(IntimacyView view)
    {
        if (view.Notice is not { } key)
            return null;
        if (key == IntimacyView.TunedNotice)
        {
            return Loc.GetString(view.NoticeFromPartner ? "wg-intimacy-tuned-by" : "wg-intimacy-tuned-self",
                ("name", view.Partner),
                ("pace", Loc.GetString($"wg-intimacy-pace-{view.Pace}")),
                ("strength", Loc.GetString($"wg-intimacy-intensity-{view.Intensity}")));
        }

        if (key.StartsWith("wg-intimacy-pose-", StringComparison.Ordinal))
            return Describe(view, key, !view.StartedHold);
        if (key.StartsWith("wg-intimacy-manner-", StringComparison.Ordinal))
            return Loc.GetString(key);
        if (key.StartsWith("wg-intimacy-order-", StringComparison.Ordinal))
            return Describe(view, key, view.NoticeFromPartner);
        // A tail's line is not that of the main action.
        if (view.Side is { } side && key == $"wg-intimacy-describe-{side}")
            return Describe(view, key, view.NoticeFromPartner);
        if (key.StartsWith("wg-intimacy-describe-", StringComparison.Ordinal) && view.Action is { } id)
            return ActionLine(view, _proto.Index<IntimacyActionPrototype>(id), view.Pace, view.Intensity, view.NoticeFromPartner);
        if (key.StartsWith("wg-intimacy-stance-", StringComparison.Ordinal)
            || key.StartsWith("wg-intimacy-move-", StringComparison.Ordinal))
            return Describe(view, key, view.NoticeFromPartner);
        if (key == "wg-intimacy-together")
            return Describe(view, key, view.NoticeFromPartner);
        if (key is "wg-intimacy-hold-released" or "wg-intimacy-hold-lost" or "wg-intimacy-stopped"
            && _view is { Hold: not PartnerHold.None } old && view.Hold == PartnerHold.None)
            return Describe(view, $"wg-intimacy-release-{old.Hold}", !old.StartedHold);
        return null;
    }

    /// <summary>Chat scales these sizes with the reader's settings. Names and descriptions stay plain text.</summary>
    private static string IntensityMarkup(string text, InteractionIntensity intensity)
    {
        var escaped = FormattedMessage.EscapeText(text);
        return intensity switch
        {
            InteractionIntensity.Gentle => $"[font size=10]{escaped}[/font]",
            InteractionIntensity.Strong => $"[font size=14][bold]{escaped}[/bold][/font]",
            _ => escaped,
        };
    }

    /// <summary>Observers only receive a line and never open the interaction window.</summary>
    internal static void NearbyLine(IUserInterfaceManager ui, NearbyInteractionLine line) =>
        ChatLine(ui, Describe(line.Key, line.Actor, line.Target, line.Solo)
            + (line.Manner == null ? string.Empty : " " + Loc.GetString(line.Manner)), "wg-intimacy-chat-nearby", line.Intensity,
            IntensityColor(line.Intensity));

    /// <summary>A line only this player sees, outside any session.</summary>
    internal static void PrivateLine(IUserInterfaceManager ui, string text) =>
        ChatLine(ui, text, "wg-intimacy-chat-private", InteractionIntensity.Normal, Lilac);

    private static void ChatLine(IUserInterfaceManager ui, string text, string labelKey, InteractionIntensity intensity,
        Color color)
    {
        var label = Loc.GetString(labelKey);
        var line = Loc.GetString("wg-intimacy-chat-line", ("label", label), ("line", text));
        var message = new ChatMessage(ChatChannel.Emotes, label, IntensityMarkup(line, intensity),
            NetEntity.Invalid, null, colorOverride: color);
        ui.GetUIController<ChatUIController>().ProcessChatMessage(message, speechBubble: false);
    }

    private void UpdateHistory(IntimacyView view)
    {
        if (view.Phase == IntimacyPhase.Attached && !IsAttached)
        {
            var knot = Describe(view, "wg-intimacy-knot-chat", !view.KnotSource);
            var shared = !view.Discreet && view.MineShareNearby && view.PartnerShareNearby;
            ChatLine(UserInterfaceManager, knot, shared ? "wg-intimacy-share-active" : "wg-intimacy-chat-private",
                view.Intensity, IntensityColor(view.Intensity));
        }

        if (view.Notice == null && view.PartnerEmote == null)
        {
            if (_view?.Revision != view.Revision)
                _notice.SetMessage(string.Empty);
            return;
        }
        var narrative = Narrative(view);
        if (narrative != null && _view?.Revision != view.Revision)
        {
            // Who changed the rhythm is never passed on to those nearby.
            var sharing = view.Notice != IntimacyView.TunedNotice && !view.Discreet && view.MineShareNearby
                && (view.Solo || view.PartnerShareNearby);
            // Stop resets the session's intensity before the release reaches the participants.
            var intensity = view.Notice == "wg-intimacy-stopped" && _view != null ? _view.Intensity : view.Intensity;
            ChatLine(UserInterfaceManager, narrative, sharing ? "wg-intimacy-share-active" : "wg-intimacy-chat-private",
                intensity, IntensityColor(intensity));
        }
        // Reserve the fixed banner for feedback that is not already in chat.
        var banner = view.Notice != null && (narrative == null || view.Notice == "wg-intimacy-stopped")
            ? Loc.GetString(view.Notice) : string.Empty;
        var emote = view.PartnerEmote == null ? string.Empty
            : Loc.GetString(view.PartnerEmote, ("partner", view.Partner));
        _notice.SetMessage((banner + " " + emote).Trim());
        var line = ((narrative ?? banner) + " " + emote).Trim();
        if (!view.Continuity)
            return;
        _history.Enqueue(line);
        if (_history.Count > 16)
            _history.Dequeue();
    }

    private void History()
    {
        if (_history.Count == 0 || _page != Page.Recent)
            return;
        var entries = Column(6);
        var title = Heading();
        title.Text = Loc.GetString("wg-intimacy-session-history");
        entries.AddChild(title);
        var latest = true;
        foreach (var line in _history.Reverse())
        {
            var entry = new RichTextLabel { Modulate = latest ? Mint : Muted };
            entry.SetMessage(line);
            latest = false;
            entries.AddChild(entry);
        }
        entries.Name = "SessionHistory";
        _body.AddChild(Plate(entries));
    }

    private void PauseControl(IntimacyView view)
    {
        if (!view.Continuity)
            return;
        var command = view.MyPause ? IntimacyCommand.Resume : IntimacyCommand.Pause;
        var button = new Button
        {
            Name = $"Control{command}",
            Text = Loc.GetString(view.MyPause ? "wg-intimacy-resume" : "wg-intimacy-pause"),
            MinHeight = 34, Modulate = view.MyPause ? Mint : Color.White,
        };
        button.OnPressed += _ => _send(new IntimacyRequest(Revision, command));
        _footer.AddChild(button);
    }
}
