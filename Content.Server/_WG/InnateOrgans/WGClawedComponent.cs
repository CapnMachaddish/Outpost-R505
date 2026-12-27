using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.InnateOrgans;

/// <summary>How a body with picked claws hit and shot before it had them.</summary>
[RegisterComponent]
public sealed partial class WGClawedComponent : Component
{
    [ViewVariables]
    public DamageSpecifier Damage = new();

    [ViewVariables]
    public float AttackRate;

    [ViewVariables]
    public SoundSpecifier? HitSound;

    [ViewVariables]
    public EntProtoId Animation;

    [ViewVariables]
    public bool CanWideSwing;

    [ViewVariables]
    public bool AltDisarm;

    /// <summary>Its gun spread multiplier; null for a body that had none.</summary>
    [ViewVariables]
    public float? Spread;
}
