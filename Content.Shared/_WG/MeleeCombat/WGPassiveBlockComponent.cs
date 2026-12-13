using Robust.Shared.GameStates;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>
/// A hand shield that still soaks blows while lowered, such as the heavy ballistic shield, which slows its bearer to a
/// crawl for it. Other hand shields block only while raised.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGPassiveBlockComponent : Component;
