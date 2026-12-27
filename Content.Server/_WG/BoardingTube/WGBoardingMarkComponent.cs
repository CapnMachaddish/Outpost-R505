namespace Content.Server._WG.BoardingTube;

/// <summary>The cut on the inside of a wall, or the collar in the hole, that a boarding tube is held by.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class WGBoardingMarkComponent : Component
{
    [ViewVariables]
    public EntityUid? Tube;
}
