using Content.Client._WG.BodyRig;
using Content.Client._WG.CharacterStudio.UI;
using Content.Client._WG.RaceProtogen;
using Content.Client._WG.RaceProtogen.UI;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.RaceProtogen.Visor;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

/// <summary>The Visor tab, which only a character whose species has a visor gets.</summary>
public sealed partial class HumanoidProfileEditor
{
    private BoxContainer? _visorTab;
    private WGVisorEditor? _visorEditor;
    private WGVisorWindow? _visorWindow;

    /// <summary>Has the window beside the studio show the visor as it is now.</summary>
    private Action? _showVisorWindow;

    /// <summary>The custom body shown last, as it is worked out from what it was made of.</summary>
    private (string Hash, Color Skin, Color Eyes, WGVisorBody? Body)? _visorBody;

    /// <summary>Adds or takes away the tab for the character's species, and shows their visor in it.</summary>
    private void UpdateVisor()
    {
        var fits = Profile != null && WGVisorCode.HasVisor(Profile.Species, _prototypeManager, _entManager.ComponentFactory);
        if (fits)
            _visorTab ??= BuildVisorTab();

        if (_visorTab != null && fits != (_visorTab.Parent == TabContainer))
        {
            if (fits)
                AddVisorTab(_visorTab);
            else
            {
                // The tabs after it move up, so a page from there on would show the wrong one.
                if (TabContainer.CurrentTab >= _visorTab.GetPositionInParent())
                    TabContainer.CurrentTab = 0;
                TabContainer.RemoveChild(_visorTab);
            }

            RefreshCreatorTabs();
        }

        UserInterfaceManager.GetUIController<CharacterStudioUIController>().EditVisor = fits ? OpenVisorWindow : null;
        if (!fits || Profile == null)
        {
            _visorWindow?.Close();
            return;
        }

        ShowVisorTab();
        _showVisorWindow?.Invoke();
        ShowStudioVisor();
    }

    /// <summary>
    /// Adds the tab before the one with saved items, which comes and goes by itself and only looks out for being the last.
    /// </summary>
    private void AddVisorTab(Control tab)
    {
        TabContainer.AddChild(tab);
        TabContainer.SetTabTitle(tab, Loc.GetString("wg-visor-tab"));
        if (_savedItemsTab.Parent != TabContainer)
            return;

        // The page that is open keeps its number, so it can't be the one that moves.
        var saved = _savedItemsTab.GetPositionInParent();
        if (TabContainer.CurrentTab >= saved)
            TabContainer.CurrentTab = 0;
        tab.SetPositionInParent(saved);
    }

    private void ShowVisorTab()
    {
        if (Profile == null)
            return;

        var (on, body) = VisorBase();
        _visorEditor?.SetVisor(Profile.Visor, Profile.Appearance.SkinColor, on, body);
    }

    /// <summary>Has the dolls of a studio that is open on this character show its visor, in the mood edited beside it.</summary>
    private void ShowStudioVisor()
    {
        UserInterfaceManager.GetUIController<CharacterStudioUIController>().Studio?.ShowVisor(_visorWindow?.Editor.Mood);
    }

    /// <summary>Another character is loaded, or this one anew: a visor that was switched off isn't theirs.</summary>
    private void ForgetVisor()
    {
        _visorEditor?.Forget();
        _visorWindow?.Editor.Forget();
    }

    /// <summary>What gives the character's visor its outline, and the custom body that has it once that is here.</summary>
    private (WGVisorBase On, WGVisorBody? Body) VisorBase()
    {
        if (Profile?.BodyRig is not { } hash || !_cfgManager.GetCVar(BodyRigCVars.Enabled))
            return (WGVisorBase.Head, null);

        var skin = Profile.Appearance.SkinColor;
        var eyes = Profile.Appearance.EyeColor;
        if (_visorBody == null || _visorBody.Value.Hash != hash || _visorBody.Value.Skin != skin || _visorBody.Value.Eyes != eyes)
        {
            if (!_entManager.System<BodyRigSystem>().TryGetBody(hash, out var rig))
                return (WGVisorBase.None, null);

            _visorBody = (hash, skin, eyes, WGVisorBody.Of(rig, skin, eyes));
        }

        return (_visorBody.Value.Body == null ? WGVisorBase.None : WGVisorBase.Part, _visorBody.Value.Body);
    }

    private WGVisorHeadPrototype? VisorHead()
    {
        return Profile != null
            && _prototypeManager.TryIndex(Profile.Species, out SpeciesPrototype? species)
            && _prototypeManager.TryIndex(species.Prototype, out var body)
            && body.TryComp<WGProtogenVisorComponent>(out var visor, _entManager.ComponentFactory)
            && _prototypeManager.TryIndex(visor.Head, out var head)
                ? head
                : null;
    }

    /// <summary>
    /// Opens the visor editor beside the studio, on the body that is open there. What is changed goes to the character and
    /// shows on the studio's dolls.
    /// </summary>
    private void OpenVisorWindow(CharacterStudioWindow studio)
    {
        if (_visorWindow is { IsOpen: true })
        {
            _visorWindow.MoveToFront();
            return;
        }

        if (VisorHead() is not { } head)
            return;

        var window = new WGVisorWindow(head);
        (BodyRigData? Rig, Color Skin, Color Eyes, WGVisorBody? Body) made = default;
        window.Editor.OnChanged += visor =>
        {
            // The creator can go on to another character while the studio asks about its edits.
            if (studio.Released)
            {
                window.Close();
                return;
            }

            SetVisor(visor);
            ShowVisorTab();
        };
        window.Editor.OnPreview += _ =>
        {
            if (studio.Released)
                return;

            ReloadProfilePreview();
            ShowStudioVisor();
        };
        studio.OnBodyShown = ShowBody;
        studio.OnClose += window.Close;
        window.OnClose += () =>
        {
            studio.OnBodyShown = null;
            studio.OnClose -= window.Close;
            if (_visorWindow != window)
                return;

            _visorWindow = null;
            _showVisorWindow = null;
            ShowStudioVisor();
        };
        _visorWindow = window;
        _showVisorWindow = ShowBody;
        ShowBody();
        window.OpenCentered();

        void ShowBody()
        {
            if (studio.Released)
            {
                window.Close();
                return;
            }

            if (Profile == null)
                return;

            var skin = Profile.Appearance.SkinColor;
            var eyes = Profile.Appearance.EyeColor;
            // Each edit in the studio makes another body, so the same one has the same picture.
            if (!ReferenceEquals(made.Rig, studio.DollBody) || made.Skin != skin || made.Eyes != eyes)
                made = (studio.DollBody, skin, eyes, WGVisorBody.Of(studio.DollBody, skin, eyes));

            var body = made.Body;
            var on = made.Rig == null ? WGVisorBase.Head : body == null ? WGVisorBase.None : WGVisorBase.Part;
            window.Editor.SetVisor(Profile.Visor, skin, on, body);
        }
    }

    private BoxContainer? BuildVisorTab()
    {
        if (VisorHead() is not { } head)
            return null;

        _visorEditor = new WGVisorEditor(head) { Name = "VisorEditor" };
        _visorEditor.OnChanged += visor =>
        {
            SetVisor(visor);
            _showVisorWindow?.Invoke();
        };
        _visorEditor.OnOpenStudio += OpenBodyRig;
        _visorEditor.OnPreview += _ =>
        {
            ShowVisorMood();
            ReloadProfilePreview();
            ShowStudioVisor();
        };
        return new BoxContainer
        {
            Name = "VisorTab",
            Orientation = LayoutOrientation.Vertical,
            Margin = new Thickness(8),
            Children = { _visorEditor },
        };
    }

    private void SetVisor(string visor)
    {
        if (Profile == null || Profile.Visor == visor)
            return;

        Profile = Profile.WithVisor(visor);
        SetDirty();
    }

    /// <summary>Puts the mood that is being edited on the preview.</summary>
    private void ShowVisorMood()
    {
        if (_visorEditor != null && _visorTab?.Parent != null)
            _entManager.System<WGProtogenVisorSystem>().Preview(PreviewDummy, _visorEditor.Mood);
    }
}
