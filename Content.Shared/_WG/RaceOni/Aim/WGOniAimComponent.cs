namespace Content.Shared._WG.RaceOni.Aim;

/// <summary>Someone whose own gun spread factor changes with what they are doing: planted as a mount, or drunk.</summary>
[RegisterComponent]
public sealed partial class WGOniAimComponent : Component
{
    /// <summary>The factor their body came with, kept while another is in force.</summary>
    [ViewVariables]
    public float? Usual;
}
