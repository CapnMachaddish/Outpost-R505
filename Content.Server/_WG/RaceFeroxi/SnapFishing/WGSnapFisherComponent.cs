using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._WG.RaceFeroxi.SnapFishing;

/// <summary>A body that catches fish with its teeth: it waits in the water, and snaps when one comes close.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGSnapFisherComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionSnapFish";

    [ViewVariables]
    public EntityUid? ActionEntity;

    /// <summary>The shortest and longest wait for a fish, in seconds.</summary>
    [DataField]
    public float MinWait = 10f;

    [DataField]
    public float MaxWait = 20f;

    /// <summary>How long a fish stays within reach.</summary>
    [DataField]
    public TimeSpan Window = TimeSpan.FromSeconds(2);

    /// <summary>What one snap costs, a miss too.</summary>
    [DataField]
    public float StaminaCost = 25f;

    /// <summary>The least time between two catches.</summary>
    [DataField]
    public TimeSpan CatchWait = TimeSpan.FromMinutes(2);

    [DataField]
    public SoundSpecifier SnapSound = new SoundPathSpecifier("/Audio/Effects/bite.ogg");

    [DataField]
    public SoundSpecifier SplashSound = new SoundPathSpecifier("/Audio/Effects/Fluids/splash.ogg");

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReadyAt;

    [ViewVariables]
    public bool Waiting;

    /// <summary>Whether a fish is within reach right now.</summary>
    [ViewVariables]
    public bool Near;

    /// <summary>When the fish comes, and once it is there, when it leaves.</summary>
    [ViewVariables, AutoPausedField]
    public TimeSpan NextAt;
}
