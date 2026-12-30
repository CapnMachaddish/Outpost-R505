using System.Numerics;
using Content.Shared._WG.DockingTube;
using Content.Shared.Atmos;
using Content.Shared.DeviceLinking;
using Robust.Shared.Physics.Dynamics.Joints;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.DockingTube;

/// <summary>What a docking tube is doing.</summary>
public enum WGDockingTubeState : byte
{
    /// <summary>In its housing.</summary>
    Stowed,

    /// <summary>Going out a tile at a time, open to space.</summary>
    Extending,

    /// <summary>Out and closed by its port, taking on air.</summary>
    Filling,

    /// <summary>Out, with its hatch free to open.</summary>
    Out,

    /// <summary>Coming in a tile at a time.</summary>
    Retracting,

    /// <summary>Torn, cast off and losing its air, with a few seconds left for whoever is inside.</summary>
    Leaking,
}

/// <summary>
/// The housing of a docking tube: a hatch in the hull that runs a short, fragile passage with a docking port at its end
/// straight out from the ship. What it looks and sounds like is up to the style in its <see cref="WGDockingTubeVisualsComponent"/>.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class WGDockingTubeComponent : Component
{
    /// <summary>Most tiles it reaches, the one with the port included.</summary>
    [DataField]
    public int Reach = 4;

    /// <summary>Time to run out or take in one tile.</summary>
    [DataField]
    public TimeSpan StepTime = TimeSpan.FromSeconds(1);

    /// <summary>Time between two pulses of air into the passage.</summary>
    [DataField]
    public TimeSpan FillTime = TimeSpan.FromSeconds(0.5);

    /// <summary>Most pulses of air it takes before the hatch is freed with what there is.</summary>
    [DataField]
    public int FillPulses = 20;

    /// <summary>Pressure the passage is filled to, in kPa.</summary>
    [DataField]
    public float FillPressure = Atmospherics.OneAtmosphere;

    /// <summary>Time between two looks at the load on a docked passage.</summary>
    [DataField]
    public TimeSpan WatchTime = TimeSpan.FromSeconds(0.5);

    /// <summary>Time after docking before the load counts, while the two ships settle.</summary>
    [DataField]
    public TimeSpan DockGrace = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How hard one docked ship may push off from the other before the passage tears, in metres a second squared. The pull
    /// this comes to grows with the mass of both ships, so a nudge is safe and flying off isn't, whatever their size.
    /// </summary>
    [DataField]
    public float TearPull = 1.2f;

    /// <summary>Least pull that tears the passage, in newtons, so that bumping into a pod doesn't.</summary>
    [DataField]
    public float MinTearForce = 30f;

    /// <summary>Looks in a row that have to find it overloaded for it to tear. The first one warns.</summary>
    [DataField]
    public int TearLooks = 3;

    /// <summary>Share of what it holds from which it creaks.</summary>
    [DataField]
    public float CreakShare = 0.6f;

    /// <summary>Time between two creaks.</summary>
    [DataField]
    public TimeSpan CreakTime = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Turn of one docked ship against the other, from how they came to rest, that tears the passage of a small ship, in
    /// degrees. A larger ship is given more: see <see cref="DockSpin"/>.
    /// </summary>
    [DataField]
    public float TearAngle = 6f;

    /// <summary>
    /// Spin a ship may still have when it docks without tearing the passage, in degrees a second. The dock's spring is
    /// weak against a large hull, so the same leftover spin swings one much further than a small shuttle.
    /// </summary>
    [DataField]
    public float DockSpin = 3f;

    /// <summary>
    /// How far the dock's rest follows the two hulls from one look to the next, in degrees. Large ships docked askew take
    /// a minute to press flush, and would load the dock until it tore if its rest stayed where they first lay.
    /// </summary>
    [DataField]
    public float EaseAngle = 0.25f;

    /// <summary>Most turn any ship is allowed, in degrees.</summary>
    [DataField]
    public float MaxTearAngle = 45f;

    /// <summary>Time a torn passage lasts before it goes, with whoever is still in it.</summary>
    [DataField]
    public TimeSpan LeakTime = TimeSpan.FromSeconds(5);

    /// <summary>Speed at which it pushes loose things out of its way, in tiles a second.</summary>
    [DataField]
    public float PushSpeed = 2f;

    /// <summary>Time it gives a thing to get clear before it pushes again.</summary>
    [DataField]
    public TimeSpan PushTime = TimeSpan.FromSeconds(0.25);

    /// <summary>Pushes it tries before it stops short instead.</summary>
    [DataField]
    public int PushTries = 10;

    /// <summary>Time to weld a torn passage back in.</summary>
    [DataField]
    public TimeSpan RepairTime = TimeSpan.FromSeconds(10);

    /// <summary>Welding fuel that takes.</summary>
    [DataField]
    public float RepairFuel = 15f;

    [DataField]
    public EntProtoId Section = "WGDockingTubeSection";

    [DataField]
    public EntProtoId Port = "WGDockingTubePort";

    [DataField]
    public ProtoId<SinkPortPrototype> ExtendPort = "On";

    [DataField]
    public ProtoId<SinkPortPrototype> RetractPort = "Off";

    [DataField]
    public ProtoId<SinkPortPrototype> TogglePort = "Toggle";

    /// <summary>Whether the passage is torn and has to be welded back in first.</summary>
    [DataField]
    public bool Torn;

    /// <summary>Air taken back out of the passage, kept for the next time it goes out.</summary>
    [DataField]
    public GasMixture Reserve = new(Atmospherics.CellVolume);

    // The rest isn't saved: the passage is taken in before its ship is.

    [ViewVariables]
    public WGDockingTubeState State = WGDockingTubeState.Stowed;

    /// <summary>The passage's walls, one entity a tile, nearest the hatch first.</summary>
    [ViewVariables]
    public List<EntityUid> Sections = new();

    /// <summary>The docking port on the last tile. It moves out and in with it.</summary>
    [ViewVariables]
    public EntityUid? FittedPort;

    /// <summary>Pulses of air left before the hatch is freed.</summary>
    [ViewVariables]
    public int PulsesLeft;

    /// <summary>
    /// Hull tiles that stood beside or ahead of each section when it was laid. Any other one was built onto the passage.
    /// </summary>
    [ViewVariables]
    public HashSet<Vector2i> HullBeside = new();

    /// <summary>Whether the dock has been set to rest as the two ships came to lie, after <see cref="DockGrace"/>.</summary>
    [ViewVariables]
    public bool Settled;

    /// <summary>
    /// What holds its end to another hull when that isn't a dock, as with a boarding tube's clamp. It counts as docked, and
    /// tears the same way.
    /// </summary>
    [ViewVariables]
    public WeldJoint? Grip;

    /// <summary>The hull it has a grip on.</summary>
    [ViewVariables]
    public EntityUid? GripGrid;

    /// <summary>Whether it is cutting into that hull, for its style.</summary>
    [ViewVariables]
    public bool Cutting;

    /// <summary>Whether the hatch still has to shut once since the passage tore.</summary>
    [ViewVariables]
    public bool HatchToShut;

    /// <summary>Whether the port still has to.</summary>
    [ViewVariables]
    public bool PortToShut;

    /// <summary>Looks in a row that found it overloaded.</summary>
    [ViewVariables]
    public int Overloads;

    /// <summary>Whether the last look found a load near what it holds, or over it.</summary>
    [ViewVariables]
    public bool Strained;

    /// <summary>Whether a retracting passage's air is back in the housing.</summary>
    [ViewVariables]
    public bool Emptied;

    /// <summary>Whether an outage holds it up and those near have been told.</summary>
    [ViewVariables]
    public bool Stalled;

    /// <summary>Pushes given so far to what stands on the next tile.</summary>
    [ViewVariables]
    public int Pushes;

    /// <summary>What it is pushing, with the speed each had before.</summary>
    [ViewVariables]
    public Dictionary<EntityUid, Vector2> Pushed = new();

    /// <summary>The sounds that loop at the hatch and in the passage.</summary>
    [ViewVariables]
    public List<EntityUid> Loops = new();

    [AutoPausedField]
    public TimeSpan NextStep;

    /// <summary>When a leaking passage goes.</summary>
    [AutoPausedField]
    public TimeSpan LeakUntil;

    [AutoPausedField]
    public TimeSpan NextCreak;

    /// <summary>When the load on a newly docked port starts to count.</summary>
    [AutoPausedField]
    public TimeSpan WatchFrom;
}
