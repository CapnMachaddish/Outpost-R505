using Robust.Shared.GameStates;
using Robust.Shared.Utility;

namespace Content.Shared._WG.RaceOni.Feats;

/// <summary>
/// Someone taking part in a feat of strength, whichever side of it they are on. They can't fight, shoot, throw or use
/// anything until it ends. A body is only ever in one.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(WGOniFeatSystem))]
public sealed partial class WGOniFeatComponent : Component
{
    /// <summary>Whether they are kept from walking too.</summary>
    [DataField, AutoNetworkedField]
    public bool Rooted;

    /// <summary>The one body they may still click, which is whoever they do it with.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Partner;

    /// <summary>Whether an empty hand on them asks to join in.</summary>
    [DataField, AutoNetworkedField]
    public bool Inviting;

    /// <summary>The sign drawn over their head for all to see, if any.</summary>
    [DataField, AutoNetworkedField]
    public ResPath? Sign;

    [DataField, AutoNetworkedField]
    public Color SignColor = Color.White;
}

/// <summary>Raised on both sides when a feat begins, changes or ends for a body, for whatever draws it.</summary>
[ByRefEvent]
public readonly record struct WGOniFeatChangedEvent(bool Active);

/// <summary>Raised on someone inviting others into a feat when an empty hand is laid on them.</summary>
[ByRefEvent]
public readonly record struct WGOniFeatTouchedEvent(EntityUid User);
