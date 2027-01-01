using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.AdBeacon;

/// <summary>The adverts a shuttle console has received, oldest first. It never marks the console as busy.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class WGHelmBroadcastsComponent : Component
{
    /// <summary>Most broadcasts a console keeps.</summary>
    public const int MaxBroadcasts = 5;

    [ViewVariables, AutoNetworkedField]
    public List<WGHelmBroadcast> Broadcasts = new();

    /// <summary>The id of the broadcast from each ship or station beacon. Server only, since a broadcast can withhold its ship.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, int> Sources = new();
}

/// <summary>One advert at a helm. Everyone near the console is sent this, so it names no ship that withholds its name.</summary>
[Serializable, NetSerializable]
public readonly record struct WGHelmBroadcast(
    int Id,
    string Sender,
    string Text,
    TimeSpan Time,
    bool DuringCall,
    WGBroadcastShip? Ship);

/// <summary>The advertising ship and where it was when the advert went out.</summary>
[Serializable, NetSerializable]
public readonly record struct WGBroadcastShip(NetEntity Entity, Vector2 Position);

/// <summary>The pilot took a broadcast off their console's list.</summary>
[Serializable, NetSerializable]
public sealed class WGBroadcastDismissMessage(int id) : BoundUserInterfaceMessage
{
    public readonly int Id = id;
}
