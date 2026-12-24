using System.Numerics;
using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceOni.Horns;

/// <summary>Someone who can lower their head and charge.</summary>
[RegisterComponent]
public sealed partial class WGHornsComponent : Component
{
    [DataField]
    public EntProtoId Action = "WGActionHornsFirst";

    [DataField]
    public EntityUid? ActionEntity;

    /// <summary>How long the head is down before they run.</summary>
    [DataField]
    public TimeSpan LowerTime = TimeSpan.FromSeconds(1);

    /// <summary>How far they run, in tiles, and how fast, in tiles a second.</summary>
    [DataField]
    public float Distance = 7f;

    [DataField]
    public float Speed = 8f;

    [DataField]
    public float Stamina = 30f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(20);

    /// <summary>Blunt damage to the one they catch.</summary>
    [DataField]
    public float Damage = 12f;

    /// <summary>How far ahead of them the horns catch someone, in tiles.</summary>
    [DataField]
    public float Reach = 1.1f;

    /// <summary>How long the horns stay in a wall, and how much longer someone holding on makes it.</summary>
    [DataField]
    public TimeSpan StuckTime = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan HeldTime = TimeSpan.FromSeconds(2);

    [DataField]
    public SoundSpecifier StartSound = new SoundPathSpecifier("/Audio/Effects/thudswoosh.ogg", AudioParams.Default.WithPitchScale(0.6f).WithVolume(3f));

    [DataField]
    public SoundSpecifier WallSound = new SoundPathSpecifier("/Audio/Effects/metal_thud1.ogg", AudioParams.Default.WithVolume(3f));

    [ViewVariables]
    public TimeSpan Ready;
}

/// <summary>Someone with their head down, about to run or running. The lane they run in is there for all to see.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGChargingComponent : Component
{
    /// <summary>Half the width of the lane, in tiles, as it is drawn and as it hits.</summary>
    public const float HalfWidth = 0.42f;

    /// <summary>Where the lane starts, which way it goes in the world and how long it is, in tiles.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityCoordinates Start;

    [ViewVariables, AutoNetworkedField]
    public Vector2 Way;

    [ViewVariables, AutoNetworkedField]
    public float Length;

    /// <summary>When the head went down, and when they run.</summary>
    [ViewVariables, AutoNetworkedField, AutoPausedField]
    public TimeSpan Lowered;

    [ViewVariables, AutoNetworkedField, AutoPausedField]
    public TimeSpan Goes;

    /// <summary>Whether they are running, and until when at most.</summary>
    [ViewVariables]
    public bool UnderWay;

    [ViewVariables, AutoPausedField]
    public TimeSpan Ends;

    /// <summary>Whoever is on the horns.</summary>
    [ViewVariables]
    public EntityUid? Caught;

    /// <summary>Those they ran past already.</summary>
    [ViewVariables]
    public HashSet<EntityUid> Passed = new();
}

/// <summary>Someone whose horns are stuck in a wall. They can only tug.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class WGHornsStuckComponent : Component
{
    [ViewVariables, AutoPausedField]
    public TimeSpan Until;

    /// <summary>Whether someone has hold of them already.</summary>
    [ViewVariables]
    public bool Held;
}

/// <summary>Lower your head and charge.</summary>
public sealed partial class WGHornsActionEvent : InstantActionEvent;
