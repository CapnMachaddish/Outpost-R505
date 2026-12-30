using Content.Shared._WG.Wolfmed.Autodoc;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew.Components;

/// <summary>On an autodoc a surgeon has stocked: the bottle last put in each reservoir, so one taken away isn't replaced for free.</summary>
[RegisterComponent]
public sealed partial class WGCrewPodStockComponent : Component
{
    /// <summary>The bottle it last put in each reservoir slot, by slot index.</summary>
    [ViewVariables]
    public Dictionary<int, EntityUid> Bottles = new();
}

/// <summary>
/// What the NPC medics have done for one patient lately, whichever of them did it, so letting the patient go and
/// taking them again restarts no dose's or shock's clock. Kept by the medic system a while after the last entry.
/// </summary>
public sealed class WGCrewPatientCare
{
    /// <summary>Shocks given, counted against a paramedic's <see cref="WGCrewMedicComponent.ShocksOnSite"/>; a revival clears it.</summary>
    public int Shocks;

    /// <summary>When the next shock may be given.</summary>
    public TimeSpan NextShock;

    /// <summary>When the next stimulant dose may be given.</summary>
    public TimeSpan NextStimulant;

    /// <summary>When the next antitoxin dose may be given.</summary>
    public TimeSpan NextAntitoxin;

    /// <summary>When the next brute auto-injector may be given.</summary>
    public TimeSpan NextBrutePen;

    /// <summary>When the next burn auto-injector may be given.</summary>
    public TimeSpan NextBurnPen;

    /// <summary>Until when a paramedic leaves the patient where they lie, there being no free bed or drawer to take them to.</summary>
    public TimeSpan NoRoomUntil;

    /// <summary>The least damage the patient has had while a medic worked on them.</summary>
    public float BestDamage = float.MaxValue;

    /// <summary>The most blood, as a fraction of the normal amount, the patient has had while a medic worked on them.</summary>
    public float BestBlood;

    /// <summary>When the patient last got better under a medic: less damage or more blood.</summary>
    public TimeSpan BetterSince;

    /// <summary>When the record may be forgotten.</summary>
    public TimeSpan Until;
}

/// <summary>Which care an NPC medic gives.</summary>
public enum WGCrewMedicRank : byte
{
    /// <summary>Answers the downed and the bleeding wherever they lie aboard or on a docked ship, stabilises them,
    /// patches up minor injuries and brings anyone worse to Medical.</summary>
    Paramedic,

    /// <summary>Works the beds in Medical: the serious cases a paramedic brings in, without its limits. It runs the
    /// autodoc for anyone who needs surgery and clones the dead on the ship's genetic records.</summary>
    Surgeon,
}

/// <summary>One thing an NPC medic does for a patient, each its own do-after.</summary>
public enum WGCrewMedicAction : byte
{
    None,
    Shock,
    Cpr,
    Tourniquet,
    Dress,
    Stimulant,
    Antitoxin,
    Brute,
    Burn,

    /// <summary>Restored lost blood with a blood pack.</summary>
    Blood,

    /// <summary>Closed cuts and punctures with a suture.</summary>
    Suture,

    /// <summary>A surgeon put the patient in the autodoc and started a run.</summary>
    Surgery,

    /// <summary>A surgeon took a living player's genetic record for cloning, at their asking.</summary>
    Register,

    /// <summary>A surgeon started the cloner for a player on file who died.</summary>
    Clone,

    /// <summary>A surgeon operated by hand at a table, the pod being busy or missing.</summary>
    TableSurgery,

    /// <summary>A brute auto-injector for heavy brute damage.</summary>
    BrutePen,

    /// <summary>A burn auto-injector for heavy burns.</summary>
    BurnPen,
}

/// <summary>One step of a hand operation: the part, the surgery that owns the step, the step and its base seconds.</summary>
public readonly record struct WGCrewTableStep(EntityUid Part, EntProtoId Surgery, EntProtoId Step, float Seconds);

/// <summary>
/// An NPC medic: finds patients on its home grid and the ships docked to it, treats them a step at a time, and
/// (as a paramedic) drags anyone who needs more to a free bed in Medical, or the unrevivable dead to the morgue. A
/// surgeon takes bed patients who need surgery to a free autodoc, keeps it stocked, and clones players on the ship's
/// genetic records. Its supplies never run out. Added by the medic crew roles.
/// </summary>
[RegisterComponent]
public sealed partial class WGCrewMedicComponent : Component
{
    /// <summary>Which care it gives.</summary>
    [DataField]
    public WGCrewMedicRank Rank = WGCrewMedicRank.Paramedic;

    /// <summary>A paramedic leaves a patient with more damage than this to Medical rather than treating it where they lie.</summary>
    [DataField]
    public float SeriousDamage = 100f;

    /// <summary>The item whose effect dresses a bleeding part.</summary>
    [DataField]
    public EntProtoId Gauze = "Gauze";

    /// <summary>The item whose effect patches brute damage.</summary>
    [DataField]
    public EntProtoId Brutepack = "Brutepack";

    /// <summary>The item whose effect restores lost blood.</summary>
    [DataField]
    public EntProtoId Bloodpack = "Bloodpack";

    /// <summary>The blood level, as a fraction of the normal amount, below which it restores blood before other care.</summary>
    [DataField]
    public float LowBlood = 0.9f;

    /// <summary>The item whose effect patches burns.</summary>
    [DataField]
    public EntProtoId Ointment = "RegenerativeMesh";

    /// <summary>The item whose effect closes cuts and punctures, which a bruise pack leaves open.</summary>
    [DataField]
    public EntProtoId Suture = "MedicatedSuture";

    /// <summary>Given to the unconscious, at most once a minute.</summary>
    [DataField]
    public string Stimulant = "Epinephrine";

    /// <summary>Given when the patient's toxin load is above <see cref="ToxinLoad"/>, at most once a minute.</summary>
    [DataField]
    public string Antitoxin = "Dylovene";

    /// <summary>Units of stimulant or antitoxin in one dose, given straight when there is no pen for it.</summary>
    [DataField]
    public float Dose = 10f;

    /// <summary>The medipen it gives the unconscious in place of a bare stimulant dose.</summary>
    [DataField]
    public EntProtoId? StimulantPen = "EmergencyMedipen";

    /// <summary>The medipen it gives the poisoned in place of a bare antitoxin dose.</summary>
    [DataField]
    public EntProtoId? AntitoxinPen = "AntiPoisonMedipen";

    /// <summary>The auto-injector it gives for brute damage of <see cref="PenDamage"/> or more.</summary>
    [DataField]
    public EntProtoId? BrutePen = "BruteAutoInjector";

    /// <summary>The auto-injector it gives for burns of <see cref="PenDamage"/> or more.</summary>
    [DataField]
    public EntProtoId? BurnPen = "BurnAutoInjector";

    /// <summary>The damage in one group past which it reaches for that group's auto-injector.</summary>
    [DataField]
    public float PenDamage = 40f;

    /// <summary>The toxin load above which it gives antitoxin.</summary>
    [DataField]
    public float ToxinLoad = 10f;

    /// <summary>How many shocks a paramedic gives where the patient lies before taking them in.</summary>
    [DataField]
    public int ShocksOnSite = 3;

    /// <summary>
    /// What a surgeon puts in an empty autodoc reservoir slot, in slot order: the anaesthetic first, then the
    /// antibiotic. Whatever is in the reservoirs it tops back up to full before each run.
    /// </summary>
    [DataField]
    public List<EntProtoId> Reservoirs = new() { "WGWolfmedOpiateChemistryBottle", "WGSpaceacillinChemistryBottle" };

    /// <summary>Autodoc runs a surgeon starts for one patient before it takes them back to a bed.</summary>
    [DataField]
    public int OperationsPerPatient = 4;

    /// <summary>
    /// The off-map pod a surgeon works from at a table: its library and triage are what it knows, its tools and tray
    /// are its hands' tools, its reservoirs its anaesthetic.
    /// </summary>
    [DataField]
    public EntProtoId Instruments = "WGCrewSurgeonInstruments";

    /// <summary>Procedures a surgeon does by hand for one patient before it takes them back to a bed.</summary>
    [DataField]
    public int TableProcedures = 12;

    /// <summary>Multiplies a hand step's time.</summary>
    [DataField]
    public float TableSpeed = 1f;

    /// <summary>
    /// How long a surgeon waits before cloning a player on file whose body could still be brought back, so the
    /// medics get their chance first. The unrevivable and those with no body left are cloned at once.
    /// </summary>
    [DataField]
    public TimeSpan CloneAfter = TimeSpan.FromMinutes(2);

    /// <summary>The patient it has taken on, if any.</summary>
    [ViewVariables]
    public EntityUid? Patient;

    /// <summary>
    /// How long medics care for a patient who gets no better, over all their visits, before it gives them up, so a
    /// patient nothing aboard can help does not hold it (and the patient's claim) for good.
    /// </summary>
    [DataField]
    public TimeSpan HopelessTime = TimeSpan.FromSeconds(60);

    /// <summary>Counts the patients it has been given, so a plan made for an earlier one is dropped.</summary>
    [ViewVariables]
    public int Revision;

    /// <summary>The bed, morgue or autodoc a medic is taking its patient to.</summary>
    [ViewVariables]
    public EntityUid? Destination;

    /// <summary>The autodoc a surgeon's patient is in, while it attends it.</summary>
    [ViewVariables]
    public EntityUid? Pod;

    /// <summary>The operating table a surgeon's patient is on, while it works there by hand.</summary>
    [ViewVariables]
    public EntityUid? Table;

    /// <summary>Its instruments, once it has needed them. Held off the map.</summary>
    [ViewVariables]
    public EntityUid? Kit;

    /// <summary>The procedure it is doing by hand.</summary>
    [ViewVariables]
    public AutodocProcedureEntry? Procedure;

    /// <summary>The step of <see cref="Procedure"/> under way.</summary>
    [ViewVariables]
    public WGCrewTableStep? Step;

    /// <summary>Passes of a step in a row that changed nothing on the part.</summary>
    [ViewVariables]
    public int Stalls;

    /// <summary>When the last step's wounds have landed, so the next plan doesn't read them as new work.</summary>
    [ViewVariables]
    public TimeSpan TableSettle;

    /// <summary>Autodoc runs started for the current patient, or procedures begun at the table.</summary>
    [ViewVariables]
    public int Operations;

    /// <summary>Tries at taking hold of the patient it is taking somewhere, when the pull doesn't take.</summary>
    [ViewVariables]
    public int PullTries;

    /// <summary>The treatment under way.</summary>
    [ViewVariables]
    public WGCrewMedicAction Action;

    /// <summary>The body part <see cref="Action"/> is for, if any.</summary>
    [ViewVariables]
    public EntityUid? Part;

    /// <summary>Whether a treatment's do-after is under way.</summary>
    [ViewVariables]
    public bool Busy => Treatment != null;

    /// <summary>The do-after of the treatment under way; any other that finishes is one it dropped.</summary>
    [ViewVariables]
    public DoAfterId? Treatment;

    /// <summary>The last treatment finished, for tests and the admin's eye.</summary>
    [ViewVariables]
    public WGCrewMedicAction Last;

    /// <summary>When it may next say a line aloud.</summary>
    [ViewVariables]
    public TimeSpan NextLine;

    /// <summary>When a surgeon next looks through the dead on file for someone to clone.</summary>
    [ViewVariables]
    public TimeSpan NextCloneCheck;

    /// <summary>The healing items it works with, held off the map: its kit never runs out.</summary>
    [ViewVariables]
    public Dictionary<EntProtoId, EntityUid> Supplies = new();
}
