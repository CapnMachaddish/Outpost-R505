using Robust.Shared.Serialization;

namespace Content.Shared._WG.AdminObserver;

/// <summary>
/// On an entity prototype that can be shown as an avatar: the rest key swaps one layer of the avatar between the
/// state its prototype gives it and <see cref="RestState"/>. It is read from the prototype; nothing is spawned.
/// </summary>
[RegisterComponent]
public sealed partial class WGAvatarRestComponent : Component
{
    /// <summary>The RSI state drawn while the avatar rests.</summary>
    [DataField(required: true)]
    public string RestState = string.Empty;

    /// <summary>The sprite layer that changes state.</summary>
    [DataField]
    public int Layer;
}

/// <summary>Client to server: my manifested avatar lies down, or gets up again.</summary>
[Serializable, NetSerializable]
public sealed class WGAvatarToggleRestEvent : EntityEventArgs;
