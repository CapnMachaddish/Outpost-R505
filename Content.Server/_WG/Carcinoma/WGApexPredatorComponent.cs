using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Carcinoma;

/// <summary>A solitary Gut hunter with a trophy and an optional charge or distress call.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGApexPredatorComponent : Component
{
    /// <summary>One specimen left when the predator dies.</summary>
    [DataField(required: true)] public EntProtoId Specimen;

    /// <summary>Distance to haul the first living creature struck back along a charge.</summary>
    [DataField] public float HaulDistance;

    /// <summary>Sound that warns of the Choir's one call at half health.</summary>
    [DataField] public SoundSpecifier? Call;

    /// <summary>Time at which the answering leeches emerge.</summary>
    [AutoPausedField] public TimeSpan? AnswerAt;
}
