using Content.Shared.StatusEffect;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>
/// Lets the mob take status effects its own prototype leaves out, such as being flashed, stunned or knocked down.
/// </summary>
[RegisterComponent]
public sealed partial class MobStatusEffectsComponent : Component
{
    /// <summary>The effects added to those the mob already allows.</summary>
    [DataField]
    public List<ProtoId<StatusEffectPrototype>> Allow = new();
}
