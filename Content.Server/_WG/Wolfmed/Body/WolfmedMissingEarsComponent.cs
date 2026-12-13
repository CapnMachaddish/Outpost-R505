namespace Content.Server._WG.Wolfmed.Body;

/// <summary>A body whose ears, or a synth's audio pack, are out of their slot: it is deaf until they are back.</summary>
[RegisterComponent, Access(typeof(WolfmedSenseOrganSystem))]
public sealed partial class WolfmedMissingEarsComponent : Component;
