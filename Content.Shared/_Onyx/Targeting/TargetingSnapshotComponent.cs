using Content.Shared._Shitmed.Targeting; // WOLFGATE(Wolfmed): D10/WP3#7: Onyx's own Targeting stack is not vendored; use Shitmed's TargetBodyPart
using Robust.Shared.GameStates;

namespace Content.Shared._Onyx.Targeting;

// WOLFGATE(LiveFixes): not saved; it belongs to one shot or throw, and its shooter is never in the save
[RegisterComponent, NetworkedComponent, UnsavedComponent, AutoGenerateComponentState]
public sealed partial class TargetingSnapshotComponent : Component
{
    [DataField, AutoNetworkedField]
    public TargetBodyPart RequestedTarget = TargetBodyPart.Torso; // WOLFGATE(Wolfmed): D9: TargetBodyPart.Chest does not exist

    // WOLFGATE(Performance): not networked; a thrown item outlives its thrower and sent a deleted entity every state
    [ViewVariables]
    public EntityUid? Shooter;
}
