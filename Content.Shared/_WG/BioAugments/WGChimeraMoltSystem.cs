using Content.Shared.Actions;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.BioAugments;

/// <summary>Grow the Avatar's outer body for a short pursuit.</summary>
public sealed partial class WGChimeraMoltEvent : InstantActionEvent;

/// <summary>Spring toward a visible floor tile during a hunt.</summary>
public sealed partial class WGChimeraPounceEvent : WorldTargetActionEvent;

/// <summary>Replicate the active form separately from the owner's private mutation reserve.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGChimeraMoltComponent : Component
{
    /// <summary>Stage of the active hunting form.</summary>
    [AutoNetworkedField] public int Stage;
}
