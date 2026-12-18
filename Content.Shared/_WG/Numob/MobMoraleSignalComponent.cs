using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Numob;

/// <summary>What a broken mob shows over its head.</summary>
[Serializable, NetSerializable]
public enum MobMoraleSignal : byte
{
    Flee,
    Surrender,
}

/// <summary>On a numob that is fleeing or has surrendered, so clients draw the matching icon over it.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class MobMoraleSignalComponent : Component
{
    /// <summary>The icon to draw.</summary>
    [AutoNetworkedField]
    public MobMoraleSignal Signal;
}
