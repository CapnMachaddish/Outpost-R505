namespace Content.Server._WG.BoardingTube;

/// <summary>A ship a boarding tube has let go of. No other latches on to it for a while.</summary>
[RegisterComponent, UnsavedComponent, AutoGenerateComponentPause]
public sealed partial class WGBoardingRestComponent : Component
{
    [AutoPausedField]
    public TimeSpan Until;
}
