using Content.Client._WG.BodyRig;
using Content.Client._WG.BodyRig.UI;
using Content.Client._WG.CharacterStudio.UI;
using Content.Client._WG.UserInterface.Controls;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CustomMarkings;
using Content.Shared._WG.InnateOrgans;
using Robust.Shared.Utility;

namespace Content.Client.Lobby.UI;

/// <summary>The Custom body button in the Body card, which opens the character studio for the character being edited.</summary>
public sealed partial class HumanoidProfileEditor
{
    private readonly BodyRigStatsPanel _bodyRigStats = new(true);
    private BodyRigSystem? _watchedBodies;

    private void InitializeBodyRig()
    {
        BodyRigStatsHolder.AddChild(new WolfgateNestedScrollContainer
        {
            ReturnMeasure = true,
            MaxHeight = 190,
            HorizontalExpand = true,
            Children = { _bodyRigStats },
        });
        BodyRigButton.OnPressed += _ => OpenBodyRig();
        Markings.OnBodyUnderwearChanged += SetBodyRigUnderwear;
        Markings.OnDrawGarment += slot => UserInterfaceManager.GetUIController<CharacterStudioUIController>()
            .OpenBody(() => Profile, SetCustomMarkings, SetBodyRig, CharacterSlot)?.OpenGarment(slot);
        Markings.OnUnderwearShown += (slot, shown) =>
        {
            if (Profile == null)
                return;

            Profile = Profile.WithUnderwearShown(slot, shown);
            UpdateBodyRigButton();
            UpdateGenitalEditor();
            SetDirty();
            ReloadProfilePreview();
        };
        BodyRigMarkingsNote.SetMessage(FormattedMessage.FromUnformatted(Loc.GetString("wg-body-rig-creator-markings")));
    }

    /// <summary>Syncs the button with the loaded profile.</summary>
    private void UpdateBodyRig()
    {
        BodyRigButton.Visible = _cfgManager.GetCVar(BodyRigCVars.Enabled);
        UpdateBodyRigButton();
    }

    private void UpdateBodyRigButton()
    {
        BodyRigButton.Text = Loc.GetString(Profile?.BodyRig == null
            ? "wg-body-rig-creator-button-none"
            : "wg-body-rig-creator-button-worn");
        BodyRigMarkingsNote.Visible = Profile?.BodyRig != null && BodyRigButton.Visible;
        Markings.BodyUnderwear = BodyRigMarkingsNote.Visible ? Profile?.BodyRigUnderwear : null;
        Markings.SetUnderwear(Profile?.HiddenUnderwear ?? default, _cfgManager.GetCVar(CustomMarkingCVars.Enabled));
        UpdateBodyRigStats();
    }

    private void WatchBodyRig()
    {
        if (!_entManager.TrySystem(out _watchedBodies))
            return;

        _watchedBodies.BodyLoaded += OnBodyRigReceived;
        _watchedBodies.BodyMissing += OnBodyRigReceived;
        UpdateBodyRigStats();
    }

    private void UnwatchBodyRig()
    {
        if (_watchedBodies == null)
            return;

        _watchedBodies.BodyLoaded -= OnBodyRigReceived;
        _watchedBodies.BodyMissing -= OnBodyRigReceived;
        _watchedBodies = null;
    }

    private void OnBodyRigReceived(string hash)
    {
        if (hash != Profile?.BodyRig)
            return;

        // A larger canvas can shrink the saved scale before the new sprite is ready.
        var previous = Profile;
        UpdateBodyRigStats();
        if (!ReferenceEquals(previous, Profile))
            ReloadPreview();
        else
            UpdateVisor(); // WOLFGATE(RaceProtogen): the visor of the body can be shown now
    }

    /// <summary>Use the same resolved body for both the slider bounds and the preview stats.</summary>
    private void UpdateBodyRigStats()
    {
        var hash = BodyRigButton.Visible ? Profile?.BodyRig : null;
        BodyRigStatsBox.Visible = Profile != null && (hash != null || _cfgManager.GetCVar(BodyRigCVars.ShapeStats));
        BodyRigData? rig = null;
        var bodies = _watchedBodies ?? _entManager.System<BodyRigSystem>();
        if (hash != null)
            bodies.TryGetBody(hash, out rig);

        var scale = UpdateSizeControls(rig, hash != null);
        if (Profile == null || !BodyRigStatsBox.Visible)
            return;

        if (hash != null && rig == null)
            _bodyRigStats.ShowPending(bodies.IsMissing(hash));
        else
            _bodyRigStats.Show(rig, BodyRigSize.Preview(rig, scale, Profile.Density), Profile.Species.Id, InnateOrganStats.Of(Profile, _prototypeManager, false));
    }

    private void OpenBodyRig()
    {
        if (Profile == null)
            return;

        UserInterfaceManager.GetUIController<CharacterStudioUIController>()
            .OpenBody(() => Profile, SetCustomMarkings, SetBodyRig, CharacterSlot);
    }

    private void SetBodyRig(string? hash)
    {
        if (Profile == null || Profile.BodyRig == hash)
            return;

        // Old rigs may have garments painted into them. New bodies always start with separate garments.
        if (hash != null && Profile.BodyRig == null)
            Profile = Profile.WithBodyRigUnderwear(true);

        Profile = Profile.WithBodyRig(hash);
        UpdateGenitalEditor();
        UpdateBodyRigButton();
        UpdateAugments();
        SetDirty();
        ReloadPreview();
    }

    private void SetBodyRigUnderwear(bool shown)
    {
        if (Profile == null || Profile.BodyRigUnderwear == shown)
            return;

        Profile = Profile.WithBodyRigUnderwear(shown);
        UpdateGenitalEditor();
        SetDirty();
        ReloadProfilePreview();
    }

    /// <summary>Turns a preview dummy that wears a custom body to the preview's facing, so its anchors follow.</summary>
    private void SetBodyRigDirection()
    {
        _entManager.System<BodyRigSystem>().SetFacing(PreviewDummy, SpriteView.OverrideDirection ?? Direction.South);
    }
}
