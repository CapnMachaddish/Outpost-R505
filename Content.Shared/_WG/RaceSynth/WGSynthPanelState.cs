using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceSynth;

/// <summary>
/// What the chassis panel's FITTINGS tab shows: the parts only the Synth species has. Each part's own system adds its field
/// and fills it on <c>WGChassisPanelBuildEvent</c>; a null field is a part that isn't fitted.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class WGSynthPanelState;
