using Robust.Shared.Configuration;

namespace Content.Client._WG.CharacterStudio;

/// <summary>What the character studio remembers on this computer.</summary>
[CVarDefs]
public sealed class CharacterStudioCVars
{
    /// <summary>The folds of fine settings that the player left open, by id with commas between them.</summary>
    public static readonly CVarDef<string> OpenFolds =
        CVarDef.Create("wg.character_studio.open_folds", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>What the player did on purpose with each body, as <see cref="StudioNotes"/> writes it.</summary>
    public static readonly CVarDef<string> OnPurpose =
        CVarDef.Create("wg.character_studio.on_purpose", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);
}