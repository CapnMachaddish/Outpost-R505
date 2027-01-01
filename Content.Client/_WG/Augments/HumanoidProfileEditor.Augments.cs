using System.Linq;
using Content.Shared._WG.Augments;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

/// <summary>The Augments tab: cybernetic limbs, organs and implants on a clickable doll.</summary>
public sealed partial class HumanoidProfileEditor
{
    private void InitializeAugments()
    {
        TabContainer.SetTabTitle(AugmentsTab.GetPositionInParent(), Loc.GetString("wg-augments-tab"));
        AugmentEditor.OnAugmentsChanged += (augments, implants) =>
        {
            if (Profile == null)
                return;

            // A styled augment picked without a style gets the first that fits. What the player took off is up for sale;
            // implants a new limb can't hold come off and stay owned.
            Profile = WGAugmentRules.Edit(Profile, augments, implants, _prototypeManager, _entManager.ComponentFactory);
            SetDirty();
            ShowAugments(Profile);
            ReloadProfilePreview();
        };

        AugmentEditor.OnTraitStyleChanged += (slot, style) =>
        {
            if (Profile == null)
                return;

            var styles = new Dictionary<WGAugmentSlot, ProtoId<WGAugmentStylePrototype>>(Profile.AugmentTraitStyles) { [slot] = style };
            Profile = Profile.WithAugmentTraitStyles(styles);
            SetDirty();
            ShowAugments(Profile);
            ReloadProfilePreview();
        };

        AugmentEditor.OnSalesChanged += sales =>
        {
            if (Profile == null)
                return;

            Profile = Profile.WithAugmentSales(sales);
            SetDirty();
            ShowAugments(Profile);
        };

        AugmentEditor.OnBioChanged += order =>
        {
            if (Profile == null)
                return;
            Profile = Profile.WithBioOrder(order);
            SetDirty();
            ShowAugments(Profile);
        };

        // Confirming saves the profile, which buys and sells on the server; same checks as the Save button.
        AugmentEditor.OnConfirm += ConfirmAugments;
        InitializeCyborgModules();
    }

    private void ConfirmAugments()
    {
        if (Profile == null)
            return;

        if (AnatomyClearedOnSave())
        {
            OpenAnatomySaveConfirm(() => Save?.Invoke());
            return;
        }

        GenitalEditor.ResetPreview();
        Save?.Invoke();
    }

    /// <summary>Shows a profile on both pages of the tab, whose purchases come out of one bank account.</summary>
    private void ShowAugments(HumanoidCharacterProfile profile)
    {
        AugmentEditor.SetProfile(profile);
        _cyborgModules.SetProfile(profile, AugmentEditor.BioCost);
    }

    /// <summary>
    /// Takes off the augments and implants the species, the biotype or the traits now rule out, and refreshes the tab.
    /// The character still owns those it paid for; the loadout lists them as not fitted.
    /// </summary>
    private void UpdateAugments()
    {
        if (Profile == null)
            return;

        AugmentEditor.SetBioSlot(CharacterSlot);
        var fitted = WGAugmentRules.Fit(Profile, _prototypeManager, _entManager.ComponentFactory);
        if (fitted.Augments.Count != Profile.Augments.Count
            || fitted.Augments.Any(v => !Profile.Augments.TryGetValue(v.Key, out var c) || c != v.Value)
            || !fitted.AugmentImplants.SetEquals(Profile.AugmentImplants)
            || fitted.AugmentTraitStyles.Count != Profile.AugmentTraitStyles.Count)
        {
            Profile = fitted;
            ReloadProfilePreview();
        }

        ShowAugments(Profile);
    }
}
