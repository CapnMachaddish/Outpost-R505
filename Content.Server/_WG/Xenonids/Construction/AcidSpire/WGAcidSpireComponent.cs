using Content.Shared.Damage;
using Robust.Shared.Audio;

namespace Content.Server._WG.Xenonids.Construction.AcidSpire;

/// <summary>A surface emplacement that locks onto one ship at a time.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGAcidSpireComponent : Component
{
    /// <summary>Horizontal reach in tiles, also used to check landing zone overlap.</summary>
    [DataField]
    public float Range = 80f;

    /// <summary>Minimum distance between spires on the same planet.</summary>
    [DataField]
    public float Separation = 30f;

    /// <summary>Maximum live spires across the hive.</summary>
    [DataField]
    public int HiveLimit = 10;

    /// <summary>Time from the console warning to the first strike.</summary>
    [DataField]
    public TimeSpan LockTime = TimeSpan.FromSeconds(3);

    /// <summary>Time between strikes.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(4);

    /// <summary>Corrosion applied to a single engine before resistances.</summary>
    [DataField(required: true)]
    public DamageSpecifier Damage = default!;

    /// <summary>Sound at the spire and the impact.</summary>
    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/_WG/Xenonids/Xeno/alien_spitacid.ogg");

    /// <summary>Grid whose consoles received the warning.</summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>Next acquisition or range check.</summary>
    [AutoPausedField]
    public TimeSpan NextCheck;

    /// <summary>End of the lock delay or firing cooldown.</summary>
    [AutoPausedField]
    public TimeSpan NextShot;
}
