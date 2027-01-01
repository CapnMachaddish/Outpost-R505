using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Eye.Blinding.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>The Moyo's speech in light: silent, and only for eyes with a clear line to the speaker.</summary>
    private static readonly ProtoId<LanguagePrototype> WgMoyoLight = "WGMoyoLight";

    /// <summary>Whether a listener misses speech in light altogether: a wall in the way, or no sight to see it with.</summary>
    private bool WgMoyoCantSee(EntityUid listener, EntityUid source, LanguagePrototype language, bool observer)
    {
        if (language.ID != WgMoyoLight.Id || listener == source || observer)
            return false;

        return TryComp(listener, out BlindableComponent? blindable) && blindable.IsBlind ||
               !_examineSystem.InRangeUnOccluded(source, listener, VoiceRange);
    }
}
