using Content.Shared.Alert;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceChitinid.Moult;

/// <summary>
/// A body whose new shell hasn't hardened. While this is on it, the shell protects from nothing and lets a syringe in.
/// The body's own damage modifiers and injection block stay as they are, so there is nothing to put back.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGSoftShellComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan EndsAt;

    /// <summary>The modifiers a hard shell gives. Only these are cancelled out, not those of some other body.</summary>
    [DataField]
    public ProtoId<DamageModifierSetPrototype> Shell = "Chitinid";

    /// <summary>What the shell stops while it is hard.</summary>
    [DataField]
    public HashSet<ProtoId<DamageTypePrototype>> Types = new() { "Blunt", "Slash", "Piercing" };

    /// <summary>The damage that gets through, as a share of what was dealt.</summary>
    [DataField]
    public float Multiplier = 1.15f;

    [DataField]
    public ProtoId<AlertPrototype> Alert = "WGSoftShell";
}
