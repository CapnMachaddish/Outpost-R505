namespace Content.Server._WG.ShiftEnd;

/// <summary>Holds the action that reopens the shift-end panel, while a shift end is called.</summary>
[RegisterComponent]
public sealed partial class WGShiftEndActionsComponent : Component
{
    [ViewVariables]
    public EntityUid? Action;
}
