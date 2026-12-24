using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.DockingTube;

/// <summary>A torn docking tube has been welded back into its housing.</summary>
[Serializable, NetSerializable]
public sealed partial class WGDockingTubeRepairDoAfterEvent : SimpleDoAfterEvent;
