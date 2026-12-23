using System.Numerics;
using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Vigil;

/// <summary>
/// Can keep still and sense others moving close by, even past a wall. It learns that something is there and roughly
/// where, never who or what. Costs nothing until its owner starts.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGVigilComponent : Component
{
    /// <summary>The button that starts and ends it. Without one, another system calls <c>WGVigilSystem.TryStart</c>.</summary>
    [DataField]
    public EntProtoId? Action;

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>How far it reaches, in tiles.</summary>
    [DataField]
    public float Range = 8f;

    /// <summary>How long its owner keeps still before it begins.</summary>
    [DataField]
    public TimeSpan StillFor = TimeSpan.FromSeconds(2);

    /// <summary>What it picks up.</summary>
    [DataField]
    public WGVigilSounds Senses = WGVigilSounds.Running | WGVigilSounds.Voices | WGVigilSounds.Machines;

    /// <summary>How its owner is told.</summary>
    [DataField]
    public WGVigilTell Tell = WGVigilTell.Ripples;

    /// <summary>How often its owner is told, at most.</summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>How far off a shown place can be, in tiles.</summary>
    [DataField]
    public float Rough = 1f;

    /// <summary>The most it tells of at once, the nearest first.</summary>
    [DataField]
    public int Most = 12;

    /// <summary>It is done by ear: no air means no sound, the deaf can't, and a gunshot or a blast in range ends it.</summary>
    [DataField]
    public bool ByEar = true;

    /// <summary>How long a gunshot or a blast deafens someone listening.</summary>
    [DataField]
    public TimeSpan DeafenedFor = TimeSpan.FromSeconds(5);

    /// <summary>Its owner sees nothing meanwhile.</summary>
    [DataField]
    public bool EyesShut = true;
}

/// <summary>Someone keeping a vigil now. It is off again the moment they stir.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGVigilActiveComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool EyesShut;

    /// <summary>Where they stood when they began, on whatever they stand on. A ship under way doesn't count as a step.</summary>
    [ViewVariables]
    public Vector2 Spot;

    [ViewVariables]
    public TimeSpan NextTell;

    /// <summary>What was sensed since they were last told, by source. The source stays on the server.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, WGVigilContact> Contacts = new();
}

/// <summary>What gives something away.</summary>
[Flags, Serializable, NetSerializable]
public enum WGVigilSounds : byte
{
    None = 0,

    /// <summary>Running feet. Walking, sneaking and standing still are silent.</summary>
    Running = 1 << 0,

    /// <summary>Speech above a whisper.</summary>
    Voices = 1 << 1,

    /// <summary>Anything that hums as it works.</summary>
    Machines = 1 << 2,
}

/// <summary>How the one keeping watch is told what they sensed.</summary>
[Serializable, NetSerializable]
public enum WGVigilTell : byte
{
    /// <summary>Soft rings at about the right place.</summary>
    Ripples,

    /// <summary>A line of text with the direction of the nearest.</summary>
    Words,

    /// <summary>Nothing by itself: a system on the owner handles <see cref="WGVigilSensedEvent"/>.</summary>
    None,
}

/// <summary>One thing sensed: how it gave itself away and about how far off it is, turned with the floor.</summary>
[Serializable, NetSerializable]
public readonly record struct WGVigilContact(Vector2 Offset, WGVigilSounds Kind);

/// <summary>Raised on someone keeping a vigil with what they sensed since the last time.</summary>
[ByRefEvent]
public readonly record struct WGVigilSensedEvent(IReadOnlyList<WGVigilContact> Contacts);

/// <summary>Raised on someone when their vigil ends.</summary>
[ByRefEvent]
public readonly record struct WGVigilEndedEvent;

/// <summary>The action that starts and ends a vigil.</summary>
public sealed partial class WGVigilActionEvent : InstantActionEvent;

/// <summary>Raised on someone who has kept still for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGVigilDoAfterEvent : SimpleDoAfterEvent;

/// <summary>Sent to one player: the ripples to draw around them now.</summary>
[Serializable, NetSerializable]
public sealed class WGVigilRipplesEvent : EntityEventArgs
{
    public List<WGVigilContact> Ripples = new();
}
