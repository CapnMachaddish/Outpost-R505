using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.InnateOrgans;

/// <summary>A body that finds creatures by echo. Gunfire nearby strains its ears until it can't.</summary>
[RegisterComponent]
public sealed partial class WGEchoEarsComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionEcho";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>How far an echo comes back from, in metres.</summary>
    [DataField]
    public float Range = 9f;

    /// <summary>The click, which everyone around hears.</summary>
    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Effects/snap.ogg", AudioParams.Default.WithVolume(-4f).WithMaxDistance(9f).WithVariation(0.05f));

    /// <summary>What a steady click adds to the volume of the sound, and how far it carries.</summary>
    [DataField]
    public float QuietVolume = -14f;

    [DataField]
    public float QuietRange = 3f;

    /// <summary>The least air pressure that carries the sound, in kPa.</summary>
    [DataField]
    public float MinPressure = 10f;

    /// <summary>How near a loud shot strains the ears, in metres.</summary>
    [DataField]
    public float ShotRange = 8f;

    /// <summary>The shots it takes to overload the ears, if they come all at once.</summary>
    [DataField]
    public float StrainLimit = 12f;

    /// <summary>Shots' worth of strain that wears off each second.</summary>
    [DataField]
    public float StrainDecay = 1.5f;

    [DataField]
    public TimeSpan OverloadTime = TimeSpan.FromSeconds(6);

    /// <summary>Blur while overloaded, out of 6.</summary>
    [DataField]
    public float OverloadBlur = 3f;

    [ViewVariables]
    public float Strain;

    [ViewVariables]
    public TimeSpan LastShot;

    /// <summary>When the ears recover; null while they work.</summary>
    [ViewVariables]
    public TimeSpan? OverloadedUntil;
}

/// <summary>Ears that echolocate. Only marks the organ, for surgery.</summary>
[RegisterComponent]
public sealed partial class WGEchoOrganComponent : Component;

public sealed partial class WGEchoActionEvent : InstantActionEvent;

/// <summary>Where the creatures were that an echo came back from, sent only to who made it.</summary>
[Serializable, NetSerializable]
public sealed class WGEchoMessage(NetCoordinates origin, float range, List<NetCoordinates> found) : EntityEventArgs
{
    public readonly NetCoordinates Origin = origin;
    public readonly float Range = range;
    public readonly List<NetCoordinates> Found = found;
}
