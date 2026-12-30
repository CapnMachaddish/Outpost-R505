namespace Content.Shared.Humanoid;

public sealed partial class HumanoidAppearanceComponent
{
    /// <summary>How heavy the body is for its size. The server fits it into the networked measurements.</summary>
    [DataField]
    public float Density = 1f;
}
