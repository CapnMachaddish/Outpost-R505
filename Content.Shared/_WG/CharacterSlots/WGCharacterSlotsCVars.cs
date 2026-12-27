using Robust.Shared.Configuration;

namespace Content.Shared._WG.CharacterSlots;

/// <summary>How the player keeps their character list.</summary>
[CVarDefs]
public sealed class WGCharacterSlotsCVars
{
    /// <summary>The slots in the order the player put them, joined by commas. A slot not named comes after them.</summary>
    public static readonly CVarDef<string> Order =
        CVarDef.Create("wg.character_order", "", CVar.CLIENTONLY | CVar.ARCHIVE);
}
