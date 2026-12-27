using Robust.Shared.Audio;

namespace Content.Shared.Humanoid.Markings;

public sealed partial class MarkingPrototype
{
    /// <summary>The body layers this marking takes the place of, which aren't drawn while it shows: a naga's tail its legs.</summary>
    [DataField]
    public HashSet<HumanoidVisualLayers> ReplacesLayers { get; private set; } = new();

    /// <summary>What a body wearing this marking sounds like as it moves, whatever it walks on or wears on its feet.</summary>
    [DataField]
    public SoundSpecifier? Footsteps { get; private set; }
}
