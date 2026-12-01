using Robust.Shared.Configuration;

namespace Content.Shared._WG.CharacterPreview;

/// <summary>Settings for the character editor's preview.</summary>
[CVarDefs]
public sealed class CharacterPreviewCVars
{
    /// <summary>Which floor tile the preview character stands on; 0 is none. See <c>WGPreviewFrame.Backgrounds</c>.</summary>
    public static readonly CVarDef<int> Background =
        CVarDef.Create("wg.preview_background", 0, CVar.ARCHIVE | CVar.CLIENTONLY);

    /// <summary>Whether the lobby's character preview wears job clothes.</summary>
    public static readonly CVarDef<bool> LobbyClothes =
        CVarDef.Create("wg.lobby_preview_clothes", true, CVar.ARCHIVE | CVar.CLIENTONLY);

    /// <summary>Whether the lobby's character preview turns slowly on its own.</summary>
    public static readonly CVarDef<bool> LobbyAutoSpin =
        CVarDef.Create("wg.lobby_preview_spin", false, CVar.ARCHIVE | CVar.CLIENTONLY);
}
