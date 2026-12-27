using Content.Shared.Maps;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.DockingTube;

/// <summary>What a piece of a docking tube is, to the style that draws it.</summary>
[Serializable, NetSerializable]
public enum WGDockingTubePiece : byte
{
    /// <summary>The housing's door in the hull.</summary>
    Hatch,

    /// <summary>A tile of the passage.</summary>
    Section,

    /// <summary>The passage's last tile, the one its port stands on.</summary>
    End,

    /// <summary>The port, which rides at the front.</summary>
    Port,

    /// <summary>What shows on the inside of another ship's wall while a boarding tube cuts through it.</summary>
    Cut,

    /// <summary>The frame in the hole a boarding tube has cut.</summary>
    Collar,
}

/// <summary>What a docking tube is doing, to the style that draws it. All its pieces share one.</summary>
[Serializable, NetSerializable]
public enum WGDockingTubeLook : byte
{
    /// <summary>In its housing.</summary>
    Stowed,

    /// <summary>On its way out or in.</summary>
    Moving,

    /// <summary>Out and taking on air.</summary>
    Filling,

    /// <summary>Out.</summary>
    Out,

    /// <summary>Out and cutting into another ship.</summary>
    Cutting,

    /// <summary>Out, with a load on it near or over what it holds.</summary>
    Strained,

    /// <summary>Torn and about to go.</summary>
    Leaking,

    /// <summary>Gone, with its housing not welded yet.</summary>
    Torn,
}

/// <summary>
/// Everything one kind of docking tube looks and sounds like. The code asks for this and names no sprite of its own, so
/// a new look is a new one of these and its RSI ("Adding a look" in the module README).
/// </summary>
[Prototype("wgDockingTubeStyle")]
public sealed partial class WGDockingTubeStylePrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The hatch in the hull. Its door layer needs the states closed, open, opening and closing.</summary>
    [DataField(required: true)]
    public WGDockingTubePieceStyle Hatch = default!;

    /// <summary>A tile of the passage. It is drawn with its far end to the south.</summary>
    [DataField(required: true)]
    public WGDockingTubePieceStyle Section = default!;

    /// <summary>The passage's last tile, if it looks different from the others.</summary>
    [DataField]
    public WGDockingTubePieceStyle? End;

    /// <summary>The port at the front. Its door layer needs the same states as the hatch's.</summary>
    [DataField(required: true)]
    public WGDockingTubePieceStyle Port = default!;

    /// <summary>The inside of the wall a boarding tube cuts into. Only for a boarding tube.</summary>
    [DataField]
    public WGDockingTubePieceStyle? Cut;

    /// <summary>The frame in the hole it leaves. Only for a boarding tube.</summary>
    [DataField]
    public WGDockingTubePieceStyle? Collar;

    /// <summary>
    /// The passage's floor. No other thing may lay it, as a tile of it always belongs to a tube, and no tool may lift it.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<ContentTileDefinition> Floor;

    /// <summary>
    /// Colour of the ship's layers when its radar colour can't be told: it has none, hides it, or it is near white.
    /// </summary>
    [DataField]
    public Color FallbackColor = Color.FromHex("#ffa04d");

    /// <summary>An effect at the hatch as the passage goes.</summary>
    [DataField]
    public EntProtoId? TearEffect;

    /// <summary>Each tile out or in.</summary>
    [DataField(required: true)]
    public SoundSpecifier StepSound = default!;

    /// <summary>Loops at the hatch while it moves.</summary>
    [DataField(required: true)]
    public SoundSpecifier MoveSound = default!;

    /// <summary>It can't do what was asked.</summary>
    [DataField(required: true)]
    public SoundSpecifier DenySound = default!;

    /// <summary>A load near what it holds, at the hatch and in the passage.</summary>
    [DataField(required: true)]
    public SoundSpecifier StrainSound = default!;

    /// <summary>It tears, and once more as it goes.</summary>
    [DataField(required: true)]
    public SoundSpecifier TearSound = default!;

    /// <summary>Loops in the passage while its air runs out.</summary>
    [DataField(required: true)]
    public SoundSpecifier LeakSound = default!;

    /// <summary>Loops at the hatch meanwhile.</summary>
    [DataField(required: true)]
    public SoundSpecifier AlarmSound = default!;

    /// <summary>A boarding tube's clamp biting into a hull.</summary>
    [DataField]
    public SoundSpecifier? ClampSound;

    /// <summary>Loops at both sides of the wall while it cuts.</summary>
    [DataField]
    public SoundSpecifier? CutSound;

    /// <summary>The wall giving way.</summary>
    [DataField]
    public SoundSpecifier? BreachSound;

    /// <summary>Loops over the speakers of the ship it cuts into.</summary>
    [DataField]
    public SoundSpecifier? KlaxonSound;

    /// <summary>The style of one piece.</summary>
    public WGDockingTubePieceStyle GetPiece(WGDockingTubePiece piece)
    {
        return piece switch
        {
            WGDockingTubePiece.Hatch => Hatch,
            WGDockingTubePiece.Port => Port,
            WGDockingTubePiece.End => End ?? Section,
            WGDockingTubePiece.Cut => Cut ?? Section,
            WGDockingTubePiece.Collar => Collar ?? Section,
            _ => Section,
        };
    }
}

/// <summary>How one piece of a docking tube is drawn and lit.</summary>
[DataDefinition]
public sealed partial class WGDockingTubePieceStyle
{
    /// <summary>Its sprite layers, bottom first.</summary>
    [DataField(required: true)]
    public List<WGDockingTubeLayer> Layers = new();

    /// <summary>Its lights. The first that shines for the present look is lit.</summary>
    [DataField]
    public List<WGDockingTubeLight> Lights = new();
}

/// <summary>A sprite layer of a docking tube's piece.</summary>
[DataDefinition]
public sealed partial class WGDockingTubeLayer
{
    /// <summary>The sprite, state, offset, rotation, shader and own colour, as on any entity's sprite.</summary>
    [DataField(required: true)]
    public PrototypeLayerData Layer = default!;

    /// <summary>Whether it takes the ship's radar colour, times its own.</summary>
    [DataField]
    public bool ShipColor;

    /// <summary>Whether it is the door that opens and closes. A hatch and a port have exactly one.</summary>
    [DataField]
    public bool Door;

    /// <summary>The looks it is drawn for. Empty for all.</summary>
    [DataField]
    public List<WGDockingTubeLook> When = new();
}

/// <summary>A light on a docking tube's piece.</summary>
[DataDefinition]
public sealed partial class WGDockingTubeLight
{
    /// <summary>The looks it shines for. Empty for all.</summary>
    [DataField]
    public List<WGDockingTubeLook> When = new();

    [DataField]
    public Color Color = Color.White;

    /// <summary>Whether it leans towards the ship's radar colour.</summary>
    [DataField]
    public bool ShipColor;

    [DataField]
    public float Radius = 2f;

    [DataField]
    public float Energy = 1f;

    /// <summary>Time from one flash to the next, or zero for a steady light. Between flashes it dims but stays on.</summary>
    [DataField]
    public TimeSpan Blink;
}
