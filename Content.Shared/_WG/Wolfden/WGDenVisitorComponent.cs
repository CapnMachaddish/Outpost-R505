using Robust.Shared.GameStates;

namespace Content.Shared._WG.Wolfden;

/// <summary>Somebody who has been in one of Wolfden's places. Recipes that belong there ask for it.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGDenVisitorComponent : Component;
