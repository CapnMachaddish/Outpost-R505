using Content.Shared.Decals;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.SprayPainting.Components;

/// <summary>
/// Wolfgate's spray painter additions: a decal to stamp on the floor and the colour used for it.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SprayPainterExpansionComponent : Component
{
    /// <summary>
    /// Decal prototype painted on a floor click. Null means floor clicks do nothing.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<DecalPrototype>? PickedDecal;

    /// <summary>
    /// Colour used for decals, furniture and lights.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color PaintColor = Color.White;

    /// <summary>
    /// When true, clicking removes decals from a tile or clears paint from furniture and lights.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool RemovePaint;

    /// <summary>
    /// When true, repainting the same decal adds another copy instead of replacing the old one.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool AllowDuplicateDecals;

    /// <summary>
    /// How many decals may share one tile before the tile is considered full.
    /// </summary>
    [DataField]
    public int MaxDecalsPerTile = 8;
}
