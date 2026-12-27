using Content.Server._WG.ChatPortraits;
using Content.Server._WG.Headshot;
using Content.Shared.Chat;
using Robust.Shared.Player;

namespace Content.Server.Chat.Systems;

// Headshots beside spoken lines; see Content.Server/_WG/ChatPortraits.
public sealed partial class ChatSystem
{
    [Dependency] private WGChatPortraitSystem _wgPortraits = default!;

    /// <summary>Whether a voice is heard as the speaker's own: no voice mask or the like, and their name in what is shown.</summary>
    private bool WgOwnVoice(EntityUid source, TransformSpeakerNameEvent heard)
    {
        return !heard.WgDisguised && heard.VoiceName.Contains(Name(source), StringComparison.Ordinal);
    }

    /// <summary>
    /// The same for a line that shows the speaker's identity and no voice, such as an emote, so a voice changer keeps the
    /// headshot off everything its wearer does. False for a speaker with no headshot, who needs no answer.
    /// </summary>
    public bool WgOwnVoice(EntityUid source)
    {
        if (!HasComp<HeadshotComponent>(source))
            return false;

        var heard = new TransformSpeakerNameEvent(source, Name(source));
        RaiseLocalEvent(source, heard);
        return WgOwnVoice(source, heard);
    }

    /// <summary>
    /// The headshot to send one listener with a line said under the speaker's own name, or null. A listener who sees the
    /// speech bubble on a vehicle's hull doesn't see who is inside.
    /// </summary>
    private string? WgPortrait(EntityUid source, EntityUid listener, ICommonSession session, ICChatRecipientData data)
    {
        return data.BubbleSource == null ? _wgPortraits.Show(source, listener, session) : null;
    }
}
