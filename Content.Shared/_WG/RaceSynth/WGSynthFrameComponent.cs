namespace Content.Shared._WG.RaceSynth;

/// <summary>
/// The torso a Synth is built on. Its spare bay, energy coil and converter only work in this frame, so the same organ in
/// an IPC, a converted body or anyone else does nothing new.
/// </summary>
[RegisterComponent]
public sealed partial class WGSynthFrameComponent : Component;