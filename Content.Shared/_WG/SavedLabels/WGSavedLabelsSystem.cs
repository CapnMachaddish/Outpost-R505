using Content.Shared.Labels;
using Content.Shared.Labels.Components;

namespace Content.Shared._WG.SavedLabels;

/// <summary>Saves and forgets a hand labeler's labels. Loading one sets it as typing it does.</summary>
public sealed partial class WGSavedLabelsSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<WGSavedLabelsComponent>(HandLabelerUiKey.Key, subs =>
        {
            subs.Event<WGSaveLabelMessage>(OnSave);
            subs.Event<WGForgetLabelMessage>(OnForget);
        });
    }

    private void OnSave(Entity<WGSavedLabelsComponent> ent, ref WGSaveLabelMessage args)
    {
        // Only the label it is set to, which has already been through the labeler's own checks.
        if (TryComp<HandLabelerComponent>(ent, out var labeler))
            Save(ent, labeler.AssignedLabel);
    }

    private void OnForget(Entity<WGSavedLabelsComponent> ent, ref WGForgetLabelMessage args)
    {
        if (ent.Comp.Labels.Remove(args.Label))
            Dirty(ent);
    }

    /// <summary>Saves a label. False if it is empty, already saved, or the list is full.</summary>
    public bool Save(Entity<WGSavedLabelsComponent> ent, string label)
    {
        if (!CanSave(ent, label))
            return false;

        ent.Comp.Labels.Add(label);
        Dirty(ent);
        return true;
    }

    /// <summary>Whether a label can be added to the saved list.</summary>
    public bool CanSave(Entity<WGSavedLabelsComponent> ent, string label)
    {
        return label != string.Empty
               && ent.Comp.Labels.Count < ent.Comp.MaxLabels
               && !ent.Comp.Labels.Contains(label);
    }
}
