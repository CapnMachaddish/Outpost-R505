using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>Claws that change how the body they work in hits unarmed. What they add to it is their stage's.</summary>
[RegisterComponent]
public sealed partial class WGClawOrganComponent : Component
{
    [DataField]
    public DamageSpecifier Damage = new();

    [DataField]
    public float AttackRate = 1.5f;

    [DataField]
    public SoundSpecifier? HitSound;

    [DataField]
    public EntProtoId Animation = "WeaponArcClaw";
}
