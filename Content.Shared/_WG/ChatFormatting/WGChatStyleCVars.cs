using Robust.Shared.Configuration;

namespace Content.Shared._WG.ChatFormatting;

/// <summary>How much of the styling in other players' chat the client draws.</summary>
public enum WGChatStyleMode
{
    /// <summary>Colours and moving letters, unless Reduced Motion holds them still.</summary>
    Full = 0,

    /// <summary>Colours, with every letter still and the rainbow fixed.</summary>
    ColorsOnly = 1,

    /// <summary>The words as if they were never styled.</summary>
    Off = 2,
}

/// <summary>Settings for styled chat.</summary>
[CVarDefs]
public sealed class WGChatStyleCVars
{
    /// <summary>Whether players can style their in-character chat; off, their tags are dropped and the words go out plain.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.chat.style_enabled", true, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>Whether players' letters can move: shake, wave, scramble and the drifting rainbow.</summary>
    public static readonly CVarDef<bool> Motion =
        CVarDef.Create("wg.chat.style_motion", true, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>The most letters of one message that move; the rest of it is drawn still.</summary>
    public static readonly CVarDef<int> MotionLetters =
        CVarDef.Create("wg.chat.style_motion_letters", 300, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>How much styling this client draws, as a <see cref="WGChatStyleMode"/>.</summary>
    public static readonly CVarDef<int> Shown =
        CVarDef.Create("wg.chat.style_shown", (int) WGChatStyleMode.Full, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The player's saved palettes, as <see cref="WGChatPalette.WriteAll"/> writes them.</summary>
    public static readonly CVarDef<string> Palettes =
        CVarDef.Create("wg.chat.style_palettes", "", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>How far this client lightens player colours too dark for the chat, from 0 to 1; see <see cref="WGChatContrast.RatioFor"/>.</summary>
    public static readonly CVarDef<float> Brightness =
        CVarDef.Create("wg.chat.style_brightness", 0.35f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether this client shows voice colours on the radio, in place of the channel's colour.</summary>
    public static readonly CVarDef<bool> RadioVoice =
        CVarDef.Create("wg.chat.style_radio_voice", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}
