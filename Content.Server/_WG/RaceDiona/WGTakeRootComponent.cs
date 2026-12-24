using Content.Shared._Onyx.Wounds;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceDiona;

/// <summary>Can push its roots into soil, and feed, drink and mend there in bright light.</summary>
[RegisterComponent, Access(typeof(WGTakeRootSystem))]
public sealed partial class WGTakeRootComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionTakeRoot";

    [ViewVariables]
    public EntityUid? ActionEntity;

    [DataField]
    public TimeSpan RootTime = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan PullTime = TimeSpan.FromSeconds(10);

    /// <summary>Tiles that count as soil wherever they lie. Soft planet ground does without being listed.</summary>
    [DataField]
    public List<ProtoId<ContentTileDefinition>> Soil = new();

    /// <summary>How often the ground does it good. The amounts below are for each time.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(10);

    [DataField]
    public FixedPoint2 Mend = 1;

    [DataField]
    public List<ProtoId<DamageTypePrototype>> MendTypes = new() { "Blunt", "Slash" };

    /// <summary>What it may mend: only living flesh.</summary>
    [DataField]
    public HashSet<TreatmentCapability> MendCapabilities = new() { TreatmentCapability.Biological };

    [DataField]
    public float Hunger = 1f;

    [DataField]
    public float Thirst = 3f;

    /// <summary>The ground fills it no further than this, which is well fed and watered but not full.</summary>
    [DataField]
    public float HungerLimit = 150f;

    [DataField]
    public float ThirstLimit = 450f;

    /// <summary>What a planter gives up each time it does any good. Without enough of both it does none.</summary>
    [DataField]
    public float PlanterNutrition = 0.5f;

    [DataField]
    public float PlanterWater = 1f;

    /// <summary>How much water one watering pours, and how much thirst a unit quenches.</summary>
    [DataField]
    public FixedPoint2 Watering = 10;

    [DataField]
    public float ThirstPerUnit = 4f;

    /// <summary>Watering stops here, short of full.</summary>
    [DataField]
    public float WateringLimit = 550f;

    /// <summary>How much harder burning is on it while it is rooted.</summary>
    [DataField]
    public float FireMultiplier = 2f;

    /// <summary>What does its harm twice over when it is splashed or sprayed on a rooted body.</summary>
    [DataField]
    public List<ProtoId<ReagentPrototype>> WeedKillers = new() { "PlantBGone", "WeedKiller" };

    [DataField]
    public SoundSpecifier RustleSound = new SoundCollectionSpecifier("DionaLaugh", AudioParams.Default.WithVolume(-6f));

    [DataField]
    public SoundSpecifier WaterSound = new SoundPathSpecifier("/Audio/Effects/Fluids/slosh.ogg", AudioParams.Default.WithVolume(-6f));
}
