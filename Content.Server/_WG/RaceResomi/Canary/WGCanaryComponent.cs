using Content.Shared.Atmos;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceResomi.Canary;

/// <summary>Lungs that name a bad gas at the first trace of it, and cough on it sooner than others do.</summary>
[RegisterComponent]
public sealed partial class WGCanaryComponent : Component
{
    /// <summary>The gases it knows, and the partial pressure in kPa at which it notices each.</summary>
    [DataField]
    public Dictionary<Gas, float> Traces = new()
    {
        [Gas.Plasma] = 0.1f,
        [Gas.Tritium] = 0.1f,
        [Gas.CarbonDioxide] = 1f,
    };

    /// <summary>Partial pressure of oxygen in kPa under which the air is thin. Ordinary air has 21.</summary>
    [DataField]
    public float ThinOxygen = 16f;

    /// <summary>How long one gas goes unmentioned after a warning, near the place of it.</summary>
    [DataField]
    public TimeSpan Quiet = TimeSpan.FromMinutes(2);

    /// <summary>How far from a warning the next place begins, in tiles.</summary>
    [DataField]
    public float PlaceRange = 10f;

    /// <summary>Headgear that seals the face from the air around it.</summary>
    [DataField]
    public EntityWhitelist? SealedHeadgear;

    /// <summary>Time between two coughs in bad air.</summary>
    [DataField]
    public TimeSpan CoughWait = TimeSpan.FromSeconds(12);

    [DataField]
    public TimeSpan StutterTime = TimeSpan.FromSeconds(4);

    [DataField]
    public ProtoId<EmotePrototype> Cough = "Cough";

    [ViewVariables]
    public TimeSpan NextCough;

    /// <summary>What it warned of lately, and where. Oxygen stands for the lack of it.</summary>
    [ViewVariables]
    public List<WGCanaryWarning> Warnings = new();
}

/// <summary>One warning: the gas, the place, and until when that place is quiet.</summary>
public readonly record struct WGCanaryWarning(Gas Gas, EntityCoordinates Place, TimeSpan Until);

/// <summary>Raised on a body that took a breath, with the air it drew in from wherever it breathes.</summary>
[ByRefEvent]
public readonly record struct WGBreathDrawnEvent(GasMixture Air);
