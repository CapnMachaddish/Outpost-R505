using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.MeridianTraits.Hemophage;

/// <summary>
/// The pulsating tumor that replaces a hemophage's heart. While it sits in a body, that body is a hemophage.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGHemophageTumorComponent : Component
{
    /// <summary>Organ slots the tumor corrupts in its host.</summary>
    [DataField]
    public HashSet<string> CorruptSlots = new() { "liver", "lungs", "stomach", "tongue" };

    /// <summary>How long a newly implanted organ takes to be corrupted.</summary>
    [DataField]
    public TimeSpan CorruptionTime = TimeSpan.FromSeconds(60);

    /// <summary>The setting of the organ option that picks its diet.</summary>
    [DataField]
    public string Setting = "diet";

    /// <summary>It has learned to put up with ordinary food and drink.</summary>
    [DataField]
    public bool Masquerade;

    /// <summary>The tongue put in the head of a body built with it, which drinks blood once corrupted.</summary>
    [DataField]
    public EntProtoId Tongue = "WGOrganHemophageTongue";

    /// <summary>Made for a body as it was built, and not yet in it.</summary>
    [ViewVariables]
    public bool Native;
}

[Serializable, NetSerializable]
public enum WGHemophageTumorVisuals : byte
{
    Dormant,
}
