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

/// <summary>The Visor or Screen tab, which only a character whose species and biotype have one gets.</summary>
public sealed partial class HumanoidProfileEditor
{
    private BoxContainer? _visorTab;

    /// <summary>The species the tab was made for.</summary>
    private ProtoId<SpeciesPrototype>? _visorSpecies;

    private WGVisorEditor? _visorEditor;
    private WGVisorWindow? _visorWindow;

    /// <summary>Has the window beside the studio show the visor as it is now.</summary>
    private Action? _showVisorWindow;

    /// <summary>The custom body shown last, as it is worked out from what it was made of.</summary>
    private (string Hash, Color Skin, Color Eyes, WGVisorBody? Body)? _visorBody;

    /// <summary>Adds or takes away the tab for the character's species and biotype, and shows their visor in it.</summary>
    private void UpdateVisor()
    {
        var visor = VisorOf();
        // Another species has other names, another head and another one to start with.
        if (_visorTab != null && (visor == null || _visorSpecies != Profile?.Species))
        {
            _visorWindow?.Close();
            RemoveVisorTab(_visorTab);
            _visorTab = null;
            _visorEditor = null;
        }

        if (visor != null && _visorTab == null)
        {
            _visorTab = BuildVisorTab(visor);
            _visorSpecies = Profile?.Species;
            AddVisorTab(_visorTab, visor.Kind);
        }

        UserInterfaceManager.GetUIController<CharacterStudioUIController>().EditVisor = visor != null ? OpenVisorWindow : null;
        if (visor == null)
            return;

        ShowVisorTab();
        _showVisorWindow?.Invoke();
        ShowStudioVisor();
    }

    /// <summary>Has the tab and the preview follow the biotype. A visor made before is kept until the character is saved.</summary>
    private void SwitchVisor()
    {
        UpdateVisor();
        ReloadProfilePreview();
        ShowVisorMood();
    }

    /// <summary>
    /// Adds the tab before the one with saved items, which comes and goes by itself and only looks out for being the last.
    /// </summary>
    private void AddVisorTab(Control tab, WGVisorKind kind)
    {
        TabContainer.AddChild(tab);
        TabContainer.SetTabTitle(tab, Loc.GetString("wg-visor-tab", WGVisorHeads.Name(kind)));
        if (_savedItemsTab.Parent == TabContainer)
        {
            // The page that is open keeps its number, so it can't be the one that moves.
            var saved = _savedItemsTab.GetPositionInParent();
            if (TabContainer.CurrentTab >= saved)
                TabContainer.CurrentTab = 0;
            tab.SetPositionInParent(saved);
        }

        RefreshCreatorTabs();
    }

    private void RemoveVisorTab(Control tab)
    {
        // The tabs after it move up, so a page from there on would show the wrong one.
        if (TabContainer.CurrentTab >= tab.GetPositionInParent())
            TabContainer.CurrentTab = 0;
        TabContainer.RemoveChild(tab);
        RefreshCreatorTabs();
    }

    private void ShowVisorTab()
    {
        if (Profile == null)
            return;

        var (on, body) = VisorBase();
        _visorEditor?.SetVisor(Profile.Visor, Profile.Appearance.SkinColor, on, VisorHead(), body);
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
            return (VisorHead() == null ? WGVisorBase.Bare : WGVisorBase.Head, null);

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

    /// <summary>The visor of the character's body, or null for one without.</summary>
    private WGProtogenVisorComponent? VisorOf()
    {
        return Profile == null ? null : WGVisorCode.VisorOf(Profile, _prototypeManager, _entManager.ComponentFactory);
    }

    /// <summary>The head the character has now, or null for one that has no place for a visor.</summary>
    private WGVisorHeadPrototype? VisorHead()
    {
        return VisorOf() is { } visor
            && WGVisorHeads.Find(visor, Profile!, _prototypeManager) is { } id
            && _prototypeManager.TryIndex(id, out var head)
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

        if (VisorOf() is not { } visor)
            return;

        var window = new WGVisorWindow(visor);
        (BodyRigData? Rig, Color Skin, Color Eyes, WGVisorBody? Body) made = default;
        window.Editor.OnChanged += code =>
        {
            // The creator can go on to another character while the studio asks about its edits.
            if (studio.Released)
            {
                window.Close();
                return;
            }

            SetVisor(code);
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
            var head = VisorHead();
            var on = made.Rig != null
                ? body == null ? WGVisorBase.None : WGVisorBase.Part
                : head == null ? WGVisorBase.Bare : WGVisorBase.Head;
            window.Editor.SetVisor(Profile.Visor, skin, on, head, body);
        }
    }

    private BoxContainer BuildVisorTab(WGProtogenVisorComponent visor)
    {
        _visorEditor = new WGVisorEditor(visor) { Name = "VisorEditor" };
        _visorEditor.OnChanged += code =>
        {
            SetVisor(code);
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
