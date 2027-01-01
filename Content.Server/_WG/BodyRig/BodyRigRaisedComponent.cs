namespace Content.Server._WG.BodyRig;

/// <summary>
/// On a humanoid made for a player whose account may have more animation than others
/// (<see cref="Content.Shared._WG.BodyRig.BodyRigCVars.RaisedAccounts"/>), so that it may wear a body that does.
/// </summary>
[RegisterComponent]
public sealed partial class BodyRigRaisedComponent : Component;
