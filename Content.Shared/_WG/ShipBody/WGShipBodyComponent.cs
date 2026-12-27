using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.ShipBody;

/// <summary>On a ship with a mind in it: what its body does all the time. Changes seldom; clients work the rest out from the clock.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class WGShipBodyComponent : Component
{
    /// <summary>Whether a mind is in the ship, by its core or its helm. Gestures end when it isn't.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Awake;

    /// <summary>Seconds one breath of the lamps takes, or 0 for none.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Breath;

    /// <summary>The gesture that stays under all others.</summary>
    [ViewVariables, AutoNetworkedField]
    public ProtoId<WGShipGesturePrototype>? Mood;

    [ViewVariables, AutoNetworkedField]
    public TimeSpan MoodStart;

    /// <summary>What the mood is about, in the ship's own coordinates.</summary>
    [ViewVariables, AutoNetworkedField]
    public Vector2 MoodPlace;

    /// <summary>Whether the ship's mind lets it move by itself.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool Reflexes = true;

    /// <summary>Lamps and doors in rooms that were shushed. Only a warning plays on them.</summary>
    [ViewVariables, AutoNetworkedField]
    public List<NetEntity> Quiet = new();
}
