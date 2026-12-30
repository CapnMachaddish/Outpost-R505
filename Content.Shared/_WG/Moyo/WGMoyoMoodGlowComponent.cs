using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Moyo;

/// <summary>
/// The mood a Moyo gives its lights: how the antenna torch pulses while it is lit. Only the choice is sent; each client
/// works the pulse out for itself (WGMoyoMoodLight).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGMoyoMoodGlowComponent : Component
{
    [DataField, AutoNetworkedField]
    public WGMoyoMood Mood = WGMoyoMood.Steady;

    /// <summary>The torch's energy when it doesn't pulse, as on the mob's PointLight.</summary>
    [DataField]
    public float Energy = 1f;

    /// <summary>The least time between two changes of mood.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(1);

    /// <summary>Server: when the mood can change again.</summary>
    [ViewVariables]
    public TimeSpan NextChange;

    /// <summary>Client: where the torch is between its moods.</summary>
    [ViewVariables]
    public readonly WGMoyoMoodLight Light = new();
}

/// <summary>What a Moyo's lights say.</summary>
[Serializable, NetSerializable]
public enum WGMoyoMood : byte
{
    /// <summary>No mood: the torch burns evenly.</summary>
    Steady,
    Calm,
    Playful,
    Scared,
    Sad,
    Danger,
}