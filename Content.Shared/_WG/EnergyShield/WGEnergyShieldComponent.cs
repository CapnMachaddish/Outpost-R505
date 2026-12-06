using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.EnergyShield;

/// <summary>
/// Turns a Mono personal shield into a Wolfgate energy shield: it stops shots and thrown objects, lets blades and
/// fists through and collapses to EMP. It forms over any armour.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGEnergyShieldComponent : Component
{
    /// <summary>Whether shots, beams and thrown objects are stopped. Off for a stamina-only deflector.</summary>
    [DataField]
    public bool BlocksRanged = true;

    /// <summary>Whether stamina from anything but a blade, baton or fist is stopped.</summary>
    [DataField]
    public bool BlocksStamina;

    /// <summary>Charge spent per point of stamina stopped.</summary>
    [DataField]
    public float StaminaCost = 1f;

    /// <summary>Share of its charge the field keeps through an EMP. Zero collapses it.</summary>
    [DataField]
    public float EmpRetention;

    /// <summary>The field stops recharging for this long after it takes a hit.</summary>
    [DataField]
    public TimeSpan RechargeDelay = TimeSpan.FromSeconds(4);

    /// <summary>Walk and sprint multiplier for the wearer while the emitter is on.</summary>
    [DataField]
    public float SpeedModifier = 1f;

    [DataField]
    public SoundSpecifier? BlockSound = new SoundPathSpecifier("/Audio/_WG/EnergyShield/field_hit.ogg",
        AudioParams.Default.WithVolume(-4f).WithVariation(0.08f));

    /// <summary>Played when a blow passes through the field, so wearers learn that melee gets in.</summary>
    [DataField]
    public SoundSpecifier? PassSound = new SoundPathSpecifier("/Audio/_WG/EnergyShield/field_pass.ogg",
        AudioParams.Default.WithVolume(-4f).WithVariation(0.05f));

    [DataField]
    public SoundSpecifier? CollapseSound = new SoundPathSpecifier("/Audio/_WG/EnergyShield/field_down.ogg",
        AudioParams.Default.WithVariation(0.05f));

    /// <summary>Body the emitter is running on, set while it is switched on.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>When the field may start recharging again.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan RechargeAt;
}
