using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.Moyo;

/// <summary>
/// The vent's purge: granted to a body by a fitted WGMoyoVent organ. Past a radiation or toxin load the action
/// opens, and using it dumps the load into the air as a radiation burst and a cloud of ink. WGMoyoPurgeSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoPurgeComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionMoyoPurge";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>Systemic Radiation or Poison at which the purge becomes available.</summary>
    [DataField]
    public float Threshold = 40f;

    /// <summary>Share of the body's Radiation a purge removes.</summary>
    [DataField]
    public float RadiationFraction = 1f;

    /// <summary>Share of the body's Poison a purge removes.</summary>
    [DataField]
    public float PoisonFraction = 0.5f;

    /// <summary>The radiation burst spawned on the body.</summary>
    [DataField]
    public EntProtoId Burst = "WGMoyoPurgeBurst";

    /// <summary>The ink cloud spawned on the body.</summary>
    [DataField]
    public EntProtoId Ink = "WGMoyoInkCloud";

    /// <summary>Load purged per rad/s of burst intensity at its centre.</summary>
    [DataField]
    public float LoadPerIntensity = 20f;

    [DataField]
    public float MinIntensity = 2f;

    [DataField]
    public float MaxIntensity = 10f;

    /// <summary>Tiles the burst reaches before it fades to nothing.</summary>
    [DataField]
    public float BurstRange = 3f;

    /// <summary>Seconds the burst lasts; the body takes no radiation for as long.</summary>
    [DataField]
    public float BurstSeconds = 4f;

    [DataField]
    public ProtoId<ReagentPrototype> InkReagent = "WGMoyoInk";

    /// <summary>Units of ink in the cloud; it is inert, the colour is the point.</summary>
    [DataField]
    public float InkAmount = 30f;

    /// <summary>Tiles the ink spreads over.</summary>
    [DataField]
    public int InkSpread = 8;

    [DataField]
    public float InkSeconds = 8f;

    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Effects/Fluids/splat.ogg");

    /// <summary>When the body's radiation receiver comes back after a purge; null when none is owed.</summary>
    [ViewVariables]
    public TimeSpan? RestoreReceiverAt;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextUpdate;

    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);
}
