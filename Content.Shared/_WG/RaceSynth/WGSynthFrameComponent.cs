namespace Content.Shared._WG.RaceSynth;

/// <summary>
/// The torso a Synth or an IPC is built on. The spare bay, energy coil and converter only work in this frame, so the same organ
/// in a body converted to a synthetic one, or in anyone else, does nothing.
/// </summary>
[RegisterComponent]
public sealed partial class WGSynthFrameComponent : Component;