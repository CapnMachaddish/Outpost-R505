using Robust.Shared.GameStates;

namespace Content.Shared._WG.AiCoreCell;

/// <summary>An AI whose core has no power. It hears what is said beside the core and can say a few words there.</summary>
[RegisterComponent, NetworkedComponent, UnsavedComponent]
public sealed partial class WGAiAsleepComponent : Component;
