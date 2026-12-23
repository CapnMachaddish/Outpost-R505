using Content.Shared.Alert;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceCanine.Mouth;

/// <summary>
/// The teeth are busy, with a small item or a friend's collar: speech is a mumble, nothing can be eaten, and no mask or
/// hat goes on. Clicking the alert lets go.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGMouthFullComponent : Component
{
    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGMouthFull";

    /// <summary>Whether the mumble came with the full mouth, and so goes with it.</summary>
    [ViewVariables]
    public bool Mumbles;
}

/// <summary>Raised on a body that clicks the full mouth alert.</summary>
public sealed partial class WGMouthLetGoAlertEvent : BaseAlertEvent;
