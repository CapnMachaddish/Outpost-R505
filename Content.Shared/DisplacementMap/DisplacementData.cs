namespace Content.Shared.DisplacementMap;

[DataDefinition]
public sealed partial class DisplacementData
{
    /// <summary>
    /// allows you to attach different maps for layers of different sizes.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<int, PrototypeLayerData> SizeMaps = new();

    [DataField]
    public string? ShaderOverride = "DisplacedDraw"; // WOLFGATE: wizden#38042, the stencil one draws nothing in UI sprite views

    // WOLFGATE START: wizden#34876, the shader for layers that were unshaded, as a layer can only have one
    [DataField]
    public string ShaderOverrideUnshaded = "WGMarkingGlowDisplaced";
    // WOLFGATE END
}
