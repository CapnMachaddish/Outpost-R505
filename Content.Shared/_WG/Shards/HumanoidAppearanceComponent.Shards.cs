namespace Content.Shared.Humanoid;

public sealed partial class HumanoidAppearanceComponent
{
    /// <summary>Set on a body that is saved with its looks, so that being loaded doesn't give it the standard ones.</summary>
    [DataField]
    public bool WGKept;
}