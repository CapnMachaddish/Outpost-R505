using Content.Shared._Onyx.Wounds;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Moyo;

/// <summary>
/// The membrane knits itself: a slow heal of Brute and Burn and of the wounds behind them, paid for in water and
/// stopped while the body bleeds. Deep-blue never comes back this way. Driven by WGMoyoRegenerationSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoRegenerationComponent : Component
{
    /// <summary>Damage healed a second per group, spread evenly over the damage of that group the body has.</summary>
    [DataField]
    public Dictionary<ProtoId<DamageGroupPrototype>, float> Groups = new()
    {
        ["Brute"] = 0.1f,
        ["Burn"] = 0.1f,
    };

    /// <summary>Thirst spent for every point of damage that comes off, or of wound that closes once no damage is left.</summary>
    [DataField]
    public float ThirstPerPoint = 0.5f;

    /// <summary>Kinds of wound the regeneration closes: flesh, as the platelets do.</summary>
    [DataField]
    public HashSet<TreatmentCapability> MendCapabilities = new() { TreatmentCapability.Biological };

    /// <summary>Thirst spent over the last second.</summary>
    [ViewVariables]
    public float Spent;
}
