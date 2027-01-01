using Content.Shared._Onyx.Wounds;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceChitinid.Moult;

/// <summary>A body with a shell it can climb out of.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGMoultComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionMoult";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public EntProtoId Shell = "WGEmptyChitinidShell";

    [DataField]
    public TimeSpan MoultTime = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(45);

    /// <summary>How long the body must have gone unhurt.</summary>
    [DataField]
    public TimeSpan Calm = TimeSpan.FromMinutes(1);

    /// <summary>How long the new shell takes to harden.</summary>
    [DataField]
    public TimeSpan SoftTime = TimeSpan.FromMinutes(10);

    /// <summary>What it costs: about half of what a fed body holds.</summary>
    [DataField]
    public float Hunger = 75f;

    /// <summary>A body hungrier than this has nothing to grow a shell from.</summary>
    [DataField]
    public float MinHunger = 100f;

    /// <summary>The most it mends, in points of damage.</summary>
    [DataField]
    public FixedPoint2 Mends = 25;

    /// <summary>The wounds on the surface that come off with the shell, and the damage each stands for.</summary>
    [DataField]
    public Dictionary<ProtoId<WoundPrototype>, ProtoId<DamageTypePrototype>> Surface = new()
    {
        ["BluntWound"] = "Blunt",
        ["SlashWound"] = "Slash",
    };

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReadyAt;

    /// <summary>When the body can moult after it was last hurt.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan CalmAt;
}
