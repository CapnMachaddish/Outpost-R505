using Content.Shared.Chat.Prototypes;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Whether someone may do an emote its player picked or typed. What a body does by itself, such as a cough or a cry of
    /// pain, isn't asked about.
    /// </summary>
    public bool WgMayEmote(EntityUid uid, EmotePrototype emote)
    {
        var ev = new WGChosenEmoteEvent(emote);
        RaiseLocalEvent(uid, ref ev);
        return !ev.Cancelled;
    }
}

/// <summary>Raised on a body before an emote its player picked from the menu, or whose sound a typed emote would make.</summary>
[ByRefEvent]
public record struct WGChosenEmoteEvent(EmotePrototype Emote)
{
    public bool Cancelled;
}