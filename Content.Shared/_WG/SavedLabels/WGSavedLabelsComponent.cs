using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.SavedLabels;

/// <summary>A hand labeler that remembers labels, so one can be put back without typing it again.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(WGSavedLabelsSystem))]
public sealed partial class WGSavedLabelsComponent : Component
{
    /// <summary>The saved labels, oldest first.</summary>
    [DataField, AutoNetworkedField]
    public List<string> Labels = new();

    /// <summary>How many labels it holds.</summary>
    [DataField, AutoNetworkedField]
    public int MaxLabels = 10;
}

/// <summary>Saves the label the hand labeler is set to.</summary>
[Serializable, NetSerializable]
public sealed class WGSaveLabelMessage : BoundUserInterfaceMessage;

/// <summary>Takes a label off the saved list.</summary>
[Serializable, NetSerializable]
public sealed class WGForgetLabelMessage(string label) : BoundUserInterfaceMessage
{
    public readonly string Label = label;
}
