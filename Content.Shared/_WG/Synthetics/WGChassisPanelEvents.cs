using Content.Shared._WG.RaceSynth;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Synthetics;

/// <summary>A mechanic's multitool linking into someone else's chassis panel.</summary>
[Serializable, NetSerializable]
public sealed partial class WGChassisPanelLinkDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Raised on a body when its chassis bay has opened or shut.</summary>
[ByRefEvent]
public readonly record struct WGChassisBayToggledEvent(bool Open);

/// <summary>Raised on a component about to be seated in a free slot of a body part. A refusal is the loc key of the reason.</summary>
[ByRefEvent]
public record struct WGChassisSeatAttemptEvent(EntityUid Part, string? Refusal = null);

/// <summary>Raised on a body before an overclock tick heats its torso, for software to send that heat into another part.</summary>
[ByRefEvent]
public record struct WGChassisHeatEvent(EntityUid Part, FixedPoint2 Heat);

/// <summary>Raised on a body while the server builds its chassis panel, for what only a Synth's own parts can show.</summary>
[ByRefEvent]
public readonly record struct WGChassisPanelBuildEvent(WGSynthPanelState Synth);
