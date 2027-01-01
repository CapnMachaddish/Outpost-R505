using Robust.Shared.Configuration;

namespace Content.Shared._WG.CustomMarkings;

/// <summary>Server settings for custom markings.</summary>
[CVarDefs]
public sealed class CustomMarkingCVars
{
    /// <summary>
    /// Whether characters get their custom markings and players can save new ones. Replicated so the creator can
    /// hide its button.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.custom_markings.enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Most custom markings one character can wear, one drawing in each underwear slot not counted. Replicated so the
    /// creator can show it.
    /// </summary>
    public static readonly CVarDef<int> MaxWorn =
        CVarDef.Create("wg.custom_markings.max_worn", 8, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most markings a player's library holds. Replicated so the creator can show it.</summary>
    public static readonly CVarDef<int> LibraryLimit =
        CVarDef.Create("wg.custom_markings.library_limit", 24, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Most frames a marking may be saved with; 1 allows only still markings. Art saved under a higher setting
    /// keeps its frames. Replicated so the editor can stop at it.
    /// </summary>
    public static readonly CVarDef<int> MaxFrames =
        CVarDef.Create("wg.custom_markings.max_frames", CustomMarkingRules.MaxFrames, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Whether a marking is cut to the wearer's outline and a small margin round it. Off, it draws anywhere in its
    /// frame; pixels on a hidden body part still go with the part. Replicated as every client cuts the art itself.
    /// </summary>
    public static readonly CVarDef<bool> BodyReach =
        CVarDef.Create("wg.custom_markings.body_reach", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Whether a marking may erase parts of the body under it. Off, masks are dropped from what is saved and those
    /// already saved are not applied. Replicated so the editor can hide its tool and bodies are drawn whole.
    /// </summary>
    public static readonly CVarDef<bool> EraseBody =
        CVarDef.Create("wg.custom_markings.erase_body", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Whether a marking's pixels may glow, drawn unshaded so they stay bright in the dark. Off, glow is dropped
    /// from what is saved and art already saved is drawn lit. Replicated so the editor can hide its tool and
    /// clients draw markings lit.
    /// </summary>
    public static readonly CVarDef<bool> Glow =
        CVarDef.Create("wg.custom_markings.glow", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Most new drawings one player may store in a day. Saving a drawing the server already holds doesn't count,
    /// and neither does changing an entry's name or placement. 0, the default, for no limit.
    /// </summary>
    public static readonly CVarDef<int> DailyArtLimit =
        CVarDef.Create("wg.custom_markings.daily_art_limit", 0, CVar.SERVERONLY);

    /// <summary>
    /// How many days art is kept once the server has found nothing using it: no library holds it and no saved
    /// character wears it. The server looks when it starts. Blocked art is always kept. 0 never deletes any.
    /// </summary>
    public static readonly CVarDef<int> UnusedArtDays =
        CVarDef.Create("wg.custom_markings.unused_art_days", 30, CVar.SERVERONLY);
}
