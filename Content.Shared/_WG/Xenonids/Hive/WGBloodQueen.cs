using Content.Shared.Actions;

namespace Content.Shared._WG.Xenonids.Hive;

/// <summary>Event boss. Does not displace the hive's reproductive queen.</summary>
[RegisterComponent]
public sealed partial class WGBloodQueenComponent : Component;

public sealed partial class WGBloodDrainEvent : EntityTargetActionEvent;
public sealed partial class WGMassacreEvent : InstantActionEvent;
