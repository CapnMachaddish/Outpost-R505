namespace Content.Shared._WG.FieldOfDreams;

/// <summary>One of the Field of Dreams' trees. The client sheds flakes from each one in view.</summary>
[RegisterComponent]
public sealed partial class WGDreamTreeComponent : Component
{
    /// <summary>The colour of what it sheds.</summary>
    [DataField]
    public Color Flake = Color.FromHex("#ff9cf4");
}
