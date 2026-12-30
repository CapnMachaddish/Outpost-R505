using Content.Client._WG.CharacterStudio.UI;
using Content.Shared._WG.InnateOrgans;

namespace Content.Client.Lobby.UI;

/// <summary>The Organs button in the Body card, which opens the character studio on the organs of the character being edited.</summary>
public sealed partial class HumanoidProfileEditor
{
    private void InitializeInnateOrgans()
    {
        UserInterfaceManager.GetUIController<CharacterStudioUIController>().OrgansChanged = SetInnateOrgans;
        InnateOrgansButton.OnPressed += _ =>
        {
            if (Profile == null)
                return;

            UserInterfaceManager.GetUIController<CharacterStudioUIController>()
                .OpenBody(() => Profile, SetCustomMarkings, SetBodyRig, CharacterSlot)?.SetMode(StudioMode.Organs);
        };
    }

    /// <summary>An editor on its way out takes no more organs, unless another took its place already.</summary>
    private void ReleaseInnateOrgans()
    {
        var studio = UserInterfaceManager.GetUIController<CharacterStudioUIController>();
        // The sandbox has no operator to compare delegates with.
        if (Equals(studio.OrgansChanged, (Action<List<WGOrganPick>>) SetInnateOrgans))
            studio.OrgansChanged = null;
    }

    /// <summary>Syncs the button with the loaded profile. Adult organs only count while the server allows them.</summary>
    private void UpdateInnateOrgans()
    {
        var count = Profile?.InnateOrgans.Count ?? 0;
        if (Profile != null && !InnateOrganRules.AdultEnabled(_cfgManager))
            count -= InnateOrganRules.CountAdult(Profile.InnateOrgans, _prototypeManager);

        InnateOrgansButton.Text = Loc.GetString("wg-organ-creator-button", ("count", count));
    }

    private void SetInnateOrgans(List<WGOrganPick> organs)
    {
        if (Profile == null)
            return;

        Profile = Profile.WithInnateOrgans(organs);
        UpdateInnateOrgans();
        UpdateBloodChemistry();
        UpdateBodyRigStats();
        UpdateWalkingSoundPreview();
        SetDirty();
    }
}
