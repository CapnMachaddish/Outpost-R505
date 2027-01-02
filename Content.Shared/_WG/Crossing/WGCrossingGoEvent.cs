using Robust.Shared.Serialization;

namespace Content.Shared._WG.Crossing;

/// <summary>Tells a player's game to go on at the other server. Their character is on its way there already.</summary>
[Serializable, NetSerializable]
public sealed class WGCrossingGoEvent(string address) : EntityEventArgs
{
    public readonly string Address = address;
}
