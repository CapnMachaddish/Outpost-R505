using System.Numerics;
using Content.Shared.Radio;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.MedicalPods;

/// <summary>An emergency medical pod whose finder can send it to a medbay.</summary>
[RegisterComponent]
public sealed partial class WGPodRecallComponent : Component
{
    /// <summary>Time between the button and the lift.</summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(30);
}

/// <summary>Where recalled pods land.</summary>
[RegisterComponent]
public sealed partial class WGPodRecallPadComponent : Component
{
    /// <summary>Share of the patient's bounty paid to whoever sent the pod in. It is paid on top of the medic's bounty.</summary>
    [DataField]
    public float FinderShare = 0.15f;

    /// <summary>A pod nearer to the pad than this can't be sent in. It takes in ships docked at the station.</summary>
    [DataField]
    public float MinDistance = 300f;

    /// <summary>Places a pod can stand, from the pad. A pod takes the first free one, or the first when none is.</summary>
    [DataField]
    public List<Vector2> Slots = new() { Vector2.Zero };

    /// <summary>Channel an arrival is called out on.</summary>
    [DataField]
    public ProtoId<RadioChannelPrototype> Channel = "Medical";
}

/// <summary>A pod on its way to a pad, or waiting there for a medic.</summary>
[RegisterComponent, Access(typeof(WGPodRecallSystem))]
public sealed partial class WGRecalledPodComponent : Component
{
    /// <summary>Who sent the pod in and is paid for it.</summary>
    [ViewVariables]
    public EntityUid Finder;

    [ViewVariables]
    public EntityUid Pad;

    [ViewVariables]
    public EntityUid Patient;

    /// <summary>What the finder is paid once a medic opens the pod.</summary>
    [ViewVariables]
    public int Fee;

    [ViewVariables]
    public bool Arrived;

    /// <summary>The medic whose attempt to open the pod was let through, and when.</summary>
    [ViewVariables]
    public EntityUid? Medic;

    [ViewVariables]
    public GameTick OpenedAt;
}

/// <summary>A patient a medic has claimed from a recalled pod. They can't be sent in for a second fee.</summary>
[RegisterComponent]
public sealed partial class WGPodPatientClaimedComponent : Component;
