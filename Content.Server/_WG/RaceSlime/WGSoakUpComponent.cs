using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceSlime;

/// <summary>A body that can drink a puddle through the skin of its hand.</summary>
[RegisterComponent]
public sealed partial class WGSoakUpComponent : Component
{
    /// <summary>The most it takes in one go.</summary>
    [DataField]
    public FixedPoint2 Amount = 20;

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    [DataField]
    public ProtoId<ReagentPrototype> Water = "Water";

    /// <summary>The share of water in a puddle from which it stings.</summary>
    [DataField]
    public float StingShare = 0.5f;

    [DataField]
    public DamageSpecifier Sting = new();

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Voice/Slime/slime_squish.ogg");
}
