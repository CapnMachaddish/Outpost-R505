using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Moyo;

/// <summary>
/// The body's own light takes the colour the player gave the antenna tips: the antenna torch, and with it the pulse a
/// Moyo gives off when it speaks in light. Driven by WGMoyoGlowSystem.
/// </summary>
[RegisterComponent]
public sealed partial class WGMoyoGlowComponent : Component
{
    /// <summary>Where the marking the torch takes its colour from sits.</summary>
    [DataField]
    public MarkingCategories Category = MarkingCategories.HeadTop;

    /// <summary>The markings the torch can take its colour from; the first one the body has wins.</summary>
    [DataField]
    public List<ProtoId<MarkingPrototype>> Markings = new()
    {
        "WGMoyoAntennae",
        "WGMoyoRhinophoresSlimTubes",
        "WGMoyoRhinophoresRinged",
        "WGMoyoRhinophoresLeaf",
        "WGMoyoRhinophoresLongSwept",
        "WGMoyoRhinophoresLure",
        "WGMoyoRhinophoresStubs",
    };

    /// <summary>Which of the marking's colour layers: the antenna tips, the second sprite in all of them.</summary>
    [DataField]
    public int Layer = 1;

    /// <summary>A dark pick would make a torch that lights nothing, so its brightness (HSV value) is raised to this.</summary>
    [DataField]
    public float MinimumBrightness = 0.6f;

    /// <summary>The language whose speech shows as a pulse of light.</summary>
    [DataField]
    public ProtoId<LanguagePrototype> Language = "WGMoyoLight";

    /// <summary>The pulse, spawned on the speaker in the torch's colour.</summary>
    [DataField]
    public EntProtoId Flash = "WGMoyoLightSpeechFlash";

    /// <summary>The pulse's radius for a whisper.</summary>
    [DataField]
    public float WhisperRadius = 1f;

    /// <summary>The least time between two pulses, so fast talk stacks no lights.</summary>
    [DataField]
    public TimeSpan FlashCooldown = TimeSpan.FromSeconds(0.5);

    /// <summary>When the next pulse may show.</summary>
    [ViewVariables]
    public TimeSpan NextFlash;
}
