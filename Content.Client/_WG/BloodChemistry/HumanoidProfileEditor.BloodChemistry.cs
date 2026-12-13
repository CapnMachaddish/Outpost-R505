using Content.Client._WG.BloodChemistry;
using Content.Shared._WG.Biotype;
using Content.Shared._WG.BloodChemistry;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

/// <summary>The Blood chemistry dropdown in the Body card of an organic character.</summary>
public sealed partial class HumanoidProfileEditor
{
    private BloodChemistryPicker _bloodChemistryPicker = default!;

    private void InitializeBloodChemistry()
    {
        _bloodChemistryPicker = new BloodChemistryPicker();
        _bloodChemistryPicker.OnChemistryChanged += SetBloodChemistry;
        BloodChemistryContainer.AddChild(_bloodChemistryPicker);
    }

    /// <summary>
    /// Shows an organic character's blood chemistry: a choice where the species and traits allow one, else the species'
    /// own with the reason it is fixed. Clears a pick that no longer holds. Called whenever any of them changes.
    /// </summary>
    private void UpdateBloodChemistry()
    {
        if (Profile == null)
        {
            BloodChemistryContainer.Visible = false;
            return;
        }

        var native = WGBloodChemistryRules.Native(_prototypeManager, Profile.Species);
        var offered = Profile.CanPickBloodChemistry(_prototypeManager)
            ? WGBloodChemistryRules.Offered(_prototypeManager, Profile.Species)
            : new List<WGBloodChemistryPrototype>();

        var pick = native == null || offered.Count == 0
            ? null
            : WGBloodChemistryRules.Validate(_prototypeManager, Profile.BloodChemistry, Profile.Species);
        if (pick != Profile.BloodChemistry)
        {
            Profile = Profile.WithBloodChemistry(pick);
            SetDirty();
        }

        // A synthetic body runs on hydraulic fluid, which has no chemistry to show.
        if (native == null || WGBiotypeGates.Effective(Profile, _prototypeManager) != WGBiotype.Organic)
        {
            BloodChemistryContainer.Visible = false;
            return;
        }

        BloodChemistryContainer.Visible = true;
        var locked = offered.Count == 0 ? BloodChemistryLockReason(Profile, native) : null;
        _bloodChemistryPicker.SetChemistries(native, offered, pick, locked);
    }

    /// <summary>Why a character with nothing to pick keeps the species' own blood: a trait that needs it, else the species.</summary>
    private string BloodChemistryLockReason(HumanoidCharacterProfile profile, WGBloodChemistryPrototype native)
    {
        if (!native.Locked)
        {
            foreach (var id in profile.TraitPreferences)
            {
                if (_prototypeManager.TryIndex(id, out var trait) && trait.NativeBloodOnly)
                    return Loc.GetString("wg-blood-chemistry-editor-locked-trait", ("trait", Loc.GetString(trait.Name)));
            }
        }

        return Loc.GetString("wg-blood-chemistry-editor-locked-species");
    }

    private void SetBloodChemistry(ProtoId<WGBloodChemistryPrototype>? chemistry)
    {
        if (Profile == null || Profile.BloodChemistry == chemistry)
            return;

        Profile = Profile.WithBloodChemistry(chemistry);
        SetDirty();
    }
}
