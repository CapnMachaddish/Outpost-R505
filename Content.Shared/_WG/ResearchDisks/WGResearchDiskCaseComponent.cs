using Robust.Shared.GameStates;

namespace Content.Shared._WG.ResearchDisks;

/// <summary>Storage that hands every research point disk in it to an R&amp;D server when used on one.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGResearchDiskCaseComponent : Component;
