using Content.Shared.Atmos.Components;
using Robust.Shared.GameStates;

namespace Content.Shared._WG.Construction;

/// <summary>Lets a rapid piping device build on another pipe layer; alt-click it to switch.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(WGPipeLayerSwitchSystem))]
public sealed partial class WGPipeLayerSwitchComponent : Component
{
    [DataField, AutoNetworkedField]
    public AtmosPipeLayer Layer = AtmosPipeLayer.Primary;
}
