using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.DockingTube;

/// <summary>A piece of a docking tube, drawn by its style.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(WGDockingTubeStyleSystem))]
public sealed partial class WGDockingTubeVisualsComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public ProtoId<WGDockingTubeStylePrototype> Style;

    [DataField, AutoNetworkedField]
    public WGDockingTubePiece Piece;

    [ViewVariables, AutoNetworkedField]
    public WGDockingTubeLook Look;
}
