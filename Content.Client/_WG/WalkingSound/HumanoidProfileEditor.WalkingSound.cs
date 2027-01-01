using System.Linq;
using Content.Client.Humanoid;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.WalkingSound;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Movement.Components;
using Content.Shared.Preferences;
using Content.Shared.StepTrigger.Components;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

/// <summary>The Walking Sound dropdown in the Body card and its play/pause button.</summary>
public sealed partial class HumanoidProfileEditor
{
    /// <summary>Bare feet on a tile that sets no sound of its own.</summary>
    private static readonly SoundSpecifier WgBareFeet = new SoundCollectionSpecifier("BarestepHard");

    private List<WGWalkingSoundPrototype> _wgWalkingSounds = new();

    private void InitializeWalkingSound()
    {
        _wgWalkingSounds = WGWalkingSoundRules.Ordered(_prototypeManager);
        for (var i = 0; i < _wgWalkingSounds.Count; i++)
        {
            WalkingSoundButton.AddItem(Loc.GetString(_wgWalkingSounds[i].Name), i);
        }

        WalkingSoundButton.OnItemSelected += args =>
        {
            WalkingSoundButton.SelectId(args.Id);
            SetWalkingSound(_wgWalkingSounds[args.Id]);
        };
    }

    /// <summary>Shows the profile's walking sound, the default when it names none that exists.</summary>
    private void UpdateWalkingSound()
    {
        if (Profile == null)
            return;

        var shown = WGWalkingSoundRules.Validate(Profile.WalkingSound, _prototypeManager);
        var index = _wgWalkingSounds.FindIndex(s => s.ID == shown.Id);
        if (index >= 0)
            WalkingSoundButton.SelectId(index);
    }

    private void SetWalkingSound(WGWalkingSoundPrototype picked)
    {
        if (Profile == null || Profile.WalkingSound == picked.ID)
            return;

        Profile = Profile.WithWalkingSound(picked.ID);
        SetDirty();
        UpdateWalkingSoundPreview();
    }

    private void UpdateWalkingSoundPreview()
    {
        WalkingSoundPreview.SetSound(ShoelessSteps());
    }

    /// <summary>What the edited character sounds like without shoes, in the mover's order; null when silent.</summary>
    private SoundSpecifier? ShoelessSteps()
    {
        if (Profile == null
            || !_prototypeManager.TryIndex<SpeciesPrototype>(Profile.Species, out var species)
            || !_prototypeManager.TryIndex<EntityPrototype>(species.Prototype, out var body))
            return null;

        var factory = _entManager.ComponentFactory;
        if (body.TryComp(out FootstepModifierComponent? own, factory))
            return own.FootstepSoundCollection;

        if (OrganSteps(Profile) is { } organ)
            return organ.FootstepSoundCollection;

        if (_entManager.System<HumanoidAppearanceSystem>().TryGetMarkingFootsteps(PreviewDummy, out var tail))
            return tail;

        if (_prototypeManager.TryIndex(Profile.WalkingSound, out var picked) && picked.Sound != null)
            return picked.Sound;

        return body.TryComp(out NoShoesSilentFootstepsComponent? _, factory) ? null : WgBareFeet;
    }

    /// <summary>The footsteps a picked organ gives the body, of the organs the body can have.</summary>
    private FootstepModifierComponent? OrganSteps(HumanoidCharacterProfile profile)
    {
        var factory = _entManager.ComponentFactory;
        var organs = InnateOrganRules.Validate(profile.InnateOrgans,
            InnateOrganBody.Of(profile, _prototypeManager, factory),
            InnateOrganRules.Limits.Of(_cfgManager),
            _prototypeManager);

        return organs
            .Select(pick => InnateOrganRules.GrantsOf(_prototypeManager.Index(pick.Option), _prototypeManager, factory))
            .SelectMany(grants => grants.Values)
            .Select(entry => entry.Component)
            .OfType<FootstepModifierComponent>()
            .FirstOrDefault();
    }
}
