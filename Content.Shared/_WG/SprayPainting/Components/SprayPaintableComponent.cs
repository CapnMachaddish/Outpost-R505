using Robust.Shared.GameStates;

namespace Content.Shared._WG.SprayPainting.Components;

/// <summary>
/// Marks an entity as accepting a colour from a spray painter and stores that colour so it survives a map save.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class SprayPaintableComponent : Component
{
    /// <summary>
    /// The last colour sprayed onto this entity, or null for its original appearance.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Color? PaintedColor;

    /// <summary>
    /// Whether the sprayed colour tints the entity's sprite.
    /// </summary>
    [DataField]
    public bool PaintSprite = true;

    /// <summary>
    /// Whether the sprayed colour changes a point light on the entity.
    /// </summary>
    [DataField]
    public bool PaintLight = true;

    /// <summary>
    /// Point light colour before the first coat, kept so the paint can be removed again.
    /// </summary>
    [DataField]
    public Color? OriginalLightColor;

    /// <summary>
    /// Installed bulb colour before the first coat, kept so the paint can be removed again.
    /// </summary>
    [DataField]
    public Color? OriginalBulbColor;
}
