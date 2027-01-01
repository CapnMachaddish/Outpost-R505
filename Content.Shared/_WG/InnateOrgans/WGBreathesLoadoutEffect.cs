using System.Diagnostics.CodeAnalysis;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Preferences.Loadouts.Effects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>Allows a loadout for characters that breathe a gas: by the lungs picked for them, else by their species.</summary>
public sealed partial class WGBreathesLoadoutEffect : LoadoutEffect
{
    [DataField(required: true)]
    public WGBreath Gas;

    /// <summary>The species whose own lungs breathe it.</summary>
    [DataField(required: true)]
    public List<ProtoId<SpeciesPrototype>> Species = new();

    public override bool Validate(HumanoidCharacterProfile profile, RoleLoadout loadout, ICommonSession? session, IDependencyCollection collection,
        [NotNullWhen(false)] out FormattedMessage? reason)
    {
        if (Matches(profile.Species, InnateOrganRules.Breathes(profile.InnateOrgans, collection.Resolve<IPrototypeManager>())))
        {
            reason = null;
            return true;
        }

        reason = FormattedMessage.FromUnformatted(Loc.GetString("wg-organ-loadout-restriction"));
        return false;
    }

    /// <param name="lungs">What the character's lungs breathe, where they aren't the species'.</param>
    public bool Matches(string species, WGBreath? lungs)
    {
        return lungs != null ? lungs == Gas : Species.Contains(species);
    }
}
