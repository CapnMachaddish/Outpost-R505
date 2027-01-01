using Content.Shared._WG.Biotype;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;

namespace Content.Client._WG.Biotype;

/// <summary>Client side of the biotype: it only mirrors the value onto creator dolls; the server converts bodies.</summary>
public sealed partial class WGBiotypeSystem : SharedWGBiotypeSystem
{
    /// <summary>Gives a doll what shows on a body of the character's biotype, as the server gives it to the body.</summary>
    public void DressDoll(EntityUid doll, HumanoidCharacterProfile profile)
    {
        if (IsClientSide(doll) && Proto.TryIndex<SpeciesPrototype>(profile.Species, out var species))
            SetExtras(doll, WGBiotypeRules.Resolve(profile.Biotype, species), species.ID, true);
    }
}
