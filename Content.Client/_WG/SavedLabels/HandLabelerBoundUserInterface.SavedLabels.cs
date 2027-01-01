using Content.Shared._WG.SavedLabels;
using Content.Shared.Labels.Components;

namespace Content.Client.Labels.UI;

public sealed partial class HandLabelerBoundUserInterface
{
    private void WgOpenSaved(HandLabelerWindow window)
    {
        window.WgOnSave += () =>
        {
            SendPredictedMessage(new WGSaveLabelMessage());
            WgReloadSaved();
        };
        window.WgOnForget += label =>
        {
            SendPredictedMessage(new WGForgetLabelMessage(label));
            WgReloadSaved();
        };
    }

    /// <summary>Shows the labeler's saved labels, and whether the label it is set to can join them.</summary>
    public void WgReloadSaved()
    {
        if (_window == null
            || !_entManager.TryGetComponent(Owner, out WGSavedLabelsComponent? saved)
            || !_entManager.TryGetComponent(Owner, out HandLabelerComponent? labeler))
            return;

        _window.WgSetSaved(saved.Labels, _entManager.System<WGSavedLabelsSystem>().CanSave((Owner, saved), labeler.AssignedLabel));
    }
}
