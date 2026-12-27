using System.Linq;
using Content.Client._WG.ChatInput;
using Content.Client._WG.Notifications;
using Content.Client.Administration.Managers;
using Content.Shared._WG.Notifications;
using Content.Shared._WG.StaffMentions;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Client.Audio;
using Robust.Client.Player;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.StaffMentions;

/// <summary>
/// Staff pings on the client: Tab completes an online player's username after an "@" for staff, and a ping that
/// arrives is coloured, tinted, heard and flashes the window.
/// </summary>
public sealed partial class WGStaffMentionUIController : UIController
{
    /// <summary>A burst of pings plays the sound once.</summary>
    private static readonly TimeSpan SoundCooldown = TimeSpan.FromSeconds(1);

    [Dependency] private IClientAdminManager _admin = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;

    private WGChatInputEdit? _lastEdit;
    private WGMentionCompletion? _last;
    private TimeSpan _nextSound;

    /// <summary>Whether the local player may ping: staff with their admin rights on. The server checks again.</summary>
    public bool IsStaff => _admin.IsActive();

    private IEnumerable<string> Names()
    {
        return _player.Sessions.Select(session => session.Name);
    }

    /// <summary>
    /// Tab in the chat input: completes or cycles the username after an "@". False when the local player isn't
    /// staff or the caret isn't in a ping, so Tab cycles the channel as before.
    /// </summary>
    public bool TryComplete(WGChatInputEdit edit, bool backward)
    {
        if (!IsStaff)
            return false;

        var last = ReferenceEquals(edit, _lastEdit) ? _last : null;
        if (!WGStaffMentionText.TryComplete(edit.Text, edit.CursorPosition, Names(), last, backward, out var next))
        {
            _last = null;
            return false;
        }

        _lastEdit = edit;
        _last = next;
        if (next != null)
        {
            edit.Text = next.Text;
            edit.CursorPosition = next.Caret;
        }

        return true;
    }

    /// <summary>
    /// Whether <paramref name="text"/> opens with a ping of an online player. For staff that "@" is the ping, not the
    /// emote prefix.
    /// </summary>
    public bool OpensWithPing(string text)
    {
        return text.Length > 1
            && text[0] == WGStaffMentionText.Sign
            && IsStaff
            && WGStaffMentionText.Find(text, Names()).Any(mention => mention.Start == 0);
    }

    /// <summary>
    /// Finishes a ping the server sent: the pinged name in the player's highlight colour, the line tinted with it, the
    /// sound and a window flash. Only the server sets a message's sound, so a typed fake does nothing.
    /// </summary>
    public void Apply(ChatMessage msg)
    {
        if (msg.AudioPath != WGStaffMentions.PingSound)
            return;

        msg.AudioPath = null;
        if (!Color.TryFromHex(_cfg.GetCVar(CCVars.ChatHighlightsColor), out var color))
            color = Color.FromHex(CCVars.ChatHighlightsColor.DefaultValue);

        msg.WrappedMessage = msg.WrappedMessage.Replace(
            WGStaffMentions.Open(WGStaffMentions.ServerColor),
            WGStaffMentions.Open(color.ToHex()));
        msg.MessageColorOverride = color;

        if (msg.HideChat)
            return;

        if (_timing.RealTime >= _nextSound)
        {
            _nextSound = _timing.RealTime + SoundCooldown;
            EntityManager.System<AudioSystem>().PlayGlobal(WGStaffMentions.PingSound, Filter.Local(), false,
                AudioParams.Default.WithVolume(msg.AudioVolume));
        }

        WGWindowFlash.Request(NotificationCVars.FlashHighlight);
    }
}
