using System.Numerics;
using Content.Client._WG.CyborgModules;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Lobby.UI;

/// <summary>The second page of the Augments tab: the modules the character starts with as a cyborg.</summary>
public sealed partial class HumanoidProfileEditor
{
    private WGCyborgModuleEditor _cyborgModules = default!;

    private void InitializeCyborgModules()
    {
        _cyborgModules = new WGCyborgModuleEditor { HorizontalExpand = true, VerticalExpand = true };
        var augments = AugmentsTab.GetChild(0);
        var modules = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false, Visible = false, Children = { _cyborgModules } };
        var group = new ButtonGroup();
        var augmentsPage = new Button
        {
            Text = Loc.GetString("wg-cyborg-modules-page-augments"),
            ToggleMode = true,
            Pressed = true,
            Group = group,
            MinSize = new Vector2(160, 0),
        };
        var modulesPage = new Button
        {
            Text = Loc.GetString("wg-cyborg-modules-page"),
            ToggleMode = true,
            Group = group,
            MinSize = new Vector2(160, 0),
        };
        augmentsPage.OnPressed += _ => Show(false);
        modulesPage.OnPressed += _ => Show(true);

        var pages = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 8),
            Children = { augmentsPage, modulesPage },
        };
        AugmentsTab.AddChild(pages);
        pages.SetPositionInParent(0);
        AugmentsTab.AddChild(modules);

        _cyborgModules.OnChanged += (fitted, order, sales) =>
        {
            if (Profile == null)
                return;

            Profile = Profile.WithCyborgModuleDraft(fitted, order, sales);
            SetDirty();
            ShowAugments(Profile);
        };
        _cyborgModules.OnConfirm += ConfirmAugments;

        void Show(bool shown)
        {
            augments.Visible = !shown;
            modules.Visible = shown;
        }
    }
}
