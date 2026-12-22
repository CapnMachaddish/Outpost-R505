using Content.Client._WG.ShipPa;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.Audio.InternetSound;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.Client._WG.Audio.InternetSound;

/// <summary>
/// Puts a line in chat for each song once the player hears it, with a link to where it comes from if the server gave
/// one (#396). The link runs <see cref="InternetSoundLinkCommand"/>, which opens only a link the server sent, after asking.
/// </summary>
public sealed partial class InternetSoundLinkSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private InternetSoundSystem _sounds = default!;
    [Dependency] private InternetSoundSourceSystem _sources = default!;
    [Dependency] private ShipPaMeshSystem _pa = default!;

    private const float CheckInterval = 0.5f;

    /// <summary>Links the player has been shown, by song.</summary>
    private readonly Dictionary<int, (string Title, string Url)> _links = new();

    /// <summary>Songs on their way or out of earshot, so not named in chat yet.</summary>
    private readonly Dictionary<int, InternetSoundLinkEvent> _unheard = new();

    private float _untilCheck;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<InternetSoundLinkEvent>(OnLink);
        SubscribeNetworkEvent<InternetSoundStopEvent>(ev => Forget(ev.Id));
        SubscribeNetworkEvent<InternetSoundReleaseEvent>(ev => Forget(ev.Id));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_unheard.Count == 0)
            return;

        _untilCheck -= frameTime;
        if (_untilCheck > 0f)
            return;

        _untilCheck = CheckInterval;
        foreach (var ev in new List<InternetSoundLinkEvent>(_unheard.Values))
        {
            if (!IsHeard(ev.Id))
                continue;

            _unheard.Remove(ev.Id);
            Show(ev);
        }
    }

    /// <summary>The link the server sent for a song, if any.</summary>
    public bool TryGetLink(int id, out string title, out string url)
    {
        title = string.Empty;
        url = string.Empty;
        if (!_links.TryGetValue(id, out var link))
            return false;

        (title, url) = link;
        return true;
    }

    /// <summary>
    /// The host of an https link, or null for anything else. Parsed by hand because the client sandbox forbids
    /// <c>UriKind</c>.
    /// </summary>
    public static string? HttpsHost(string url)
    {
        const string scheme = "https://";
        if (!url.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            return null;

        foreach (var c in url)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
                return null;
        }

        var authority = url.Substring(scheme.Length);
        var end = authority.IndexOfAny(new[] { '/', '?', '#' });
        if (end >= 0)
            authority = authority.Substring(0, end);

        var at = authority.LastIndexOf('@');
        if (at >= 0)
            authority = authority.Substring(at + 1);

        // An IPv6 address has colons of its own, inside brackets.
        var bracket = authority.LastIndexOf(']');
        var colon = authority.IndexOf(':', bracket + 1);
        var host = colon < 0 ? authority : authority.Substring(0, colon);
        return host.Length == 0 ? null : host;
    }

    private void OnLink(InternetSoundLinkEvent ev)
    {
        _unheard.TryAdd(ev.Id, ev);
    }

    /// <summary>Drops a stopped song the player never heard, or every one of them for id 0.</summary>
    private void Forget(int id)
    {
        if (id == 0)
            _unheard.Clear();
        else
            _unheard.Remove(id);
    }

    /// <summary>Whether the song reaches the player now, from the radio, an item or a ship's PA.</summary>
    private bool IsHeard(int id)
    {
        return _sounds.IsGlobalAudible(id)
               || _sources.AnyAudible(id)
               || _pa.IsAudible(InternetSoundResources.PathFor(id));
    }

    private void Show(InternetSoundLinkEvent ev)
    {
        var line = Loc.GetString("wg-internet-sound-link-line", ("title", FormattedMessage.EscapeText(ev.Title)));
        if (HttpsHost(ev.Url) != null)
        {
            _links[ev.Id] = (ev.Title, ev.Url);
            var open = FormattedMessage.EscapeText(Loc.GetString("wg-internet-sound-link-open"));
            line += $" [cmdlink=\"{open}\" command=\"{InternetSoundLinkCommand.Name} {ev.Id}\"]";
        }

        _ui.GetUIController<ChatUIController>()
            .ProcessChatMessage(new ChatMessage(ChatChannel.Notifications, ev.Title, line, NetEntity.Invalid, null), speechBubble: false);
    }
}
