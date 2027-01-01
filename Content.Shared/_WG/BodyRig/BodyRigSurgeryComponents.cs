using Robust.Shared.GameStates;

namespace Content.Shared._WG.BodyRig;

/// <summary>A surgery for parts of a custom body that have lost a limb, or have one put on and not yet sealed.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BodyRigReattachConditionComponent : Component;

/// <summary>A surgery that isn't done on the parts a custom body's torso and head are drawn on.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BodyRigNotCoreConditionComponent : Component;

/// <summary>A surgery step that puts the held limb back on the part it is missing from.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BodyRigReattachStepComponent : Component;

/// <summary>A surgery step that makes the limbs just put on the part work again.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BodyRigAffixStepComponent : Component;
