namespace Content.Server._WG.Wolfmed.Body;

/// <summary>A body whose tongue is out of its slot: its speech is garbled until one is back.</summary>
[RegisterComponent, Access(typeof(WolfmedSenseOrganSystem))]
public sealed partial class WolfmedMissingTongueComponent : Component;
