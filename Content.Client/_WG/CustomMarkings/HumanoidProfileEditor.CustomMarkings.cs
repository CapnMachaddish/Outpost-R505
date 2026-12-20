using Content.Client._WG.CharacterStudio.UI;
using Content.Client._WG.CustomMarkings.UI;
using Content.Shared._WG.CustomMarkings;

namespace Content.Client.Lobby.UI;

/// <summary>
/// The Custom markings card on the Markings tab: the player's markings as tiles to put on, take off and edit, and
/// the button that opens their library.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    private CustomMarkingLibraryWindow? _customMarkingWindow;
    private CustomMarkingQuickList? _customMarkingList;

    private void InitializeCustomMarkings()
    {
        CustomMarkingsButton.OnPressed += _ => OpenCustomMarkings();
        _customMarkingList = new CustomMarkingQuickList { Profile = () => Profile, Slot = () => CharacterSlot };
        _customMarkingList.OnWornChanged += SetCustomMarkings;
        _customMarkingList.OnBodyChanged += SetBodyRig;
        CustomMarkingsBody.AddChild(_customMarkingList);
        UpdateCustomMarkings();
    }

    /// <summary>Syncs the button with the loaded profile and closes a library or studio opened for the previous one.</summary>
    private void UpdateCustomMarkings()
    {
        // Saving the creator loads the character again, which the studio open on it can go on with.
        var studio = UserInterfaceManager.GetUIController<CharacterStudioUIController>();
        if (studio.IsOn(CharacterSlot) && Profile != null && SavedProfile() is { } saved && Profile.MemberwiseEquals(saved))
            CloseCustomMarkingLibrary();
        else
            CloseCustomMarkings();

        CustomMarkingsCard.Visible = _cfgManager.GetCVar(CustomMarkingCVars.Enabled);
        UpdateCustomMarkingsButton();
        _customMarkingList?.SetWorn(Profile?.CustomMarkings ?? new List<CustomMarking>());
    }

    /// <summary>Turns the tiles to face the way the preview does.</summary>
    private void SetCustomMarkingsDirection(Direction direction)
    {
        _customMarkingList?.SetDirection(direction);
    }

    private void UpdateCustomMarkingsButton()
    {
        CustomMarkingsButton.Text = Loc.GetString("wg-custom-marking-creator-button", ("worn", Profile?.CustomMarkings.Count ?? 0));
    }

    private void OpenCustomMarkings()
    {
        CloseCustomMarkingLibrary();
        if (Profile == null)
            return;

        _customMarkingWindow = new CustomMarkingLibraryWindow(() => Profile, () => CharacterSlot);
        _customMarkingWindow.SetWorn(Profile.CustomMarkings);
        _customMarkingWindow.OnWornChanged += SetCustomMarkings;
        _customMarkingWindow.OnBodyChanged += SetBodyRig;
        _customMarkingWindow.OnClose += () => _customMarkingWindow = null;
        _customMarkingWindow.OpenCentered();
    }

    private void SetCustomMarkings(List<CustomMarking> worn)
    {
        if (Profile == null)
            return;

        Profile = Profile.WithCustomMarkings(worn);
        UpdateGenitalEditor();
        UpdateCustomMarkingsButton();
        // Whichever of the two the change came from, the other shows it.
        _customMarkingList?.SetWorn(worn);
        _customMarkingWindow?.SetWorn(worn);
        ReloadProfilePreview();
    }

    private void CloseCustomMarkings()
    {
        UserInterfaceManager.GetUIController<CharacterStudioUIController>().Close();
        CloseCustomMarkingLibrary();
    }

    private void CloseCustomMarkingLibrary()
    {
        _customMarkingWindow?.Close();
        _customMarkingWindow = null;
    }
}
