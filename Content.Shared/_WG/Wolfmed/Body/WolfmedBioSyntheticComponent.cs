using Robust.Shared.GameStates;

namespace Content.Shared._WG.Wolfmed.Body;

/// <summary>
/// Bio-synthetic tissue: a part or organ grown to adapt to any host, as its description says. On the Shitmed
/// bio-synthetic parts and organs and Wolfmed's bio-synthetic kidneys and stomach. Wolfmed itself reads nothing off it; a species that rejects foreign flesh (the
/// Moyo, WGMoyoRejectionSystem) spares what carries it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WolfmedBioSyntheticComponent : Component;
