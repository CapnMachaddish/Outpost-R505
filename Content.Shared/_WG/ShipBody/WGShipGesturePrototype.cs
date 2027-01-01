using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.ShipBody;

/// <summary>One thing a ship says with its lamps, doors and hull: a score that each client plays on the parts it can see.</summary>
[Prototype("wgShipGesture")]
public sealed partial class WGShipGesturePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField]
    public LocId? Name;

    /// <summary>The gesture as a line of text, for players who have it said in words. Without one it is never said.</summary>
    [DataField]
    public LocId? Words;

    /// <summary>A Font Awesome icon for the wheel.</summary>
    [DataField]
    public string Icon = "lightbulb";

    [DataField]
    public WGGestureGroup Group;

    /// <summary>Its place on its group's wheel.</summary>
    [DataField]
    public int Order;

    /// <summary>Whether someone can choose it. The others play only when what they tell of has happened.</summary>
    [DataField]
    public bool Chosen = true;

    /// <summary>Whether a body plugged into a helm can choose it too, and not only an AI.</summary>
    [DataField]
    public bool Linked;

    /// <summary>A warning passes a shushed room, but only a few a minute do.</summary>
    [DataField]
    public bool Warning;

    /// <summary>The ship does it by itself, so each player's setting for reflexes counts and not the one for gestures.</summary>
    [DataField]
    public bool Reflex;

    /// <summary>It plays on after the ship's mind is gone.</summary>
    [DataField]
    public bool Mindless;

    /// <summary>It stays until its time is up, somebody pats the ship or another mood takes its place.</summary>
    [DataField]
    public bool Mood;

    /// <summary>People outside the hull are sent it as well.</summary>
    [DataField]
    public bool Outside;

    /// <summary>It is played where a crew member last knocked, in the rhythm they knocked.</summary>
    [DataField]
    public bool KnockBack;

    /// <summary>A pat within a second of it is a high five.</summary>
    [DataField]
    public bool HighFive;

    [DataField]
    public WGGestureReach Reach;

    [DataField]
    public WGGestureTarget Target;

    [DataField]
    public WGGestureRoute Route;

    /// <summary>What it takes from the ship's budget.</summary>
    [DataField]
    public int Cost = 1;

    /// <summary>Seconds before the same ship can do it again.</summary>
    [DataField]
    public float Cooldown = 1f;

    /// <summary>Seconds it lasts.</summary>
    [DataField(required: true)]
    public float Length;

    [DataField(required: true)]
    public List<WGGestureTrack> Tracks = new();
}

/// <summary>One kind of part in a gesture and what it does over time.</summary>
[DataDefinition]
public sealed partial class WGGestureTrack
{
    [DataField(required: true)]
    public WGGesturePart Part;

    /// <summary>In which order the parts begin.</summary>
    [DataField]
    public WGGestureOrder Order;

    /// <summary>Which of the parts take it.</summary>
    [DataField]
    public WGGesturePick Pick;

    /// <summary>Seconds between one part and the next, or one tile and the next when the order goes by distance.</summary>
    [DataField]
    public float Step;

    /// <summary>
    /// Seconds from the start, and the level then. A lamp's level is its brightness against its true one, so 1 is no change.
    /// Everything else rests at 0: a glow is full at 1, a door leaf is lifted two pixels, a plume shows, or hides at -1.
    /// </summary>
    [DataField]
    public List<Vector2> Keys = new();

    /// <summary>The level of a part whose turn hasn't come. Without it, the part waits at rest.</summary>
    [DataField]
    public float? Before;

    /// <summary>How many times the keys are played, one start every <see cref="Every"/> seconds.</summary>
    [DataField]
    public int Repeat = 1;

    [DataField]
    public float Every;

    /// <summary>The colour the part leans to while this plays.</summary>
    [DataField]
    public Color? Color;

    /// <summary>For parts picked by where they are: none further than this many tiles from the place. 0 for no limit.</summary>
    [DataField]
    public float Radius;

    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>When the sound plays, in seconds.</summary>
    [DataField]
    public List<float> At = new();

    /// <summary>Which parts the sound comes from, each in turn. It comes from the gesture's place when there are none.</summary>
    [DataField]
    public WGGesturePart From = WGGesturePart.Voice;
}

/// <summary>Which wheel a gesture is on.</summary>
public enum WGGestureGroup : byte
{
    Answers,
    Leading,
    Care,
    Ships,
}

/// <summary>What takes part in a gesture.</summary>
[Serializable, NetSerializable]
public enum WGGesturePart : byte
{
    /// <summary>Lamps, or what stands in for them in a room without a working one.</summary>
    Lamps,

    /// <summary>A glow at doors with power.</summary>
    Doors,

    /// <summary>A glow at consoles with power.</summary>
    Screens,

    /// <summary>A glow at the thing the gesture is about.</summary>
    Target,

    /// <summary>The leaves of shut doors, lifted without opening.</summary>
    Leaves,

    /// <summary>The leaves of shut doors, shaken from side to side.</summary>
    Shiver,

    /// <summary>The plumes of thrusters, drawn or hidden. No thrust.</summary>
    Plumes,

    /// <summary>A sound.</summary>
    Voice,

    /// <summary>A small shove of the view of those aboard.</summary>
    Shove,

    /// <summary>Only the hull itself: what stands in when nothing else can.</summary>
    Hull,
}

public enum WGGestureOrder : byte
{
    Together,

    /// <summary>One after another as listed: nearest first, or along the way to the target.</summary>
    Turns,

    /// <summary>By distance from the place, nearest first.</summary>
    Outward,

    /// <summary>By distance from the place, furthest first.</summary>
    Inward,
}

public enum WGGesturePick : byte
{
    All,

    /// <summary>Only the one nearest to the place, or to the person the gesture is about.</summary>
    Nearest,

    /// <summary>All but the nearest one.</summary>
    Others,

    /// <summary>Those on one side along the longer way of the room. Plumes go by the ship's own left.</summary>
    Left,

    Right,

    /// <summary>The next one on the way that the person hasn't reached.</summary>
    Ahead,

    /// <summary>Those on the side a hit came from.</summary>
    HitSide,
}

public enum WGGestureReach : byte
{
    /// <summary>The room it is played in.</summary>
    Room,

    /// <summary>That room and those next to it.</summary>
    Deck,

    /// <summary>All of the ship. Each client finds the parts it can see by itself.</summary>
    Ship,
}

public enum WGGestureTarget : byte
{
    None,

    /// <summary>It can be about something, but needn't be.</summary>
    Maybe,

    /// <summary>A thing aboard, and not a person.</summary>
    Thing,

    Person,
}

public enum WGGestureRoute : byte
{
    None,

    /// <summary>Along the way from the person nearest to the view to the target.</summary>
    ToTarget,

    /// <summary>From that person to where the ship's mind looks.</summary>
    ToView,
}
