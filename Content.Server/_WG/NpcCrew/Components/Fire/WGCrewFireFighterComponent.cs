using Content.Server._WG.Numob;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.NpcCrew.Components.Fire;

/// <summary>
/// A crewman who puts out fires on its own ship (WGCrewFireSystem): it gets something that puts fire out, stands off the flames
/// and sprays them until they are out.
/// </summary>
[RegisterComponent]
public sealed partial class WGCrewFireFighterComponent : Component
{
    /// <summary>The need met to fight a fire. The need, not this component, says what puts a fire out.</summary>
    [DataField]
    public ProtoId<MobNeedPrototype> Need = "PutOut";

    /// <summary>Duties it keeps through a fire, such as the shuttle console and the guns.</summary>
    [DataField]
    public List<string> SkipDuties = new() { "Pilot", "Gunnery" };

    /// <summary>How near, in metres, it walks to the burning tile it sprays. Kept inside the spray's reach.</summary>
    [DataField]
    public float StandRange = 2.5f;

    /// <summary>How long between two sprays.</summary>
    [DataField]
    public TimeSpan SprayGap = TimeSpan.FromSeconds(1.5);

    /// <summary>Most crewmen on a small fire.</summary>
    [DataField]
    public int PerFire = 2;

    /// <summary>Burning tiles of a fire for each crewman past <see cref="PerFire"/>, so a big fire draws more hands.</summary>
    [DataField]
    public int TilesPerFighter = 2;

    /// <summary>How far apart, in tiles, two burning tiles may be and still count as one fire.</summary>
    [DataField]
    public float FireSpan = 6f;

    /// <summary>How long it may walk without getting nearer before it gives the fire up.</summary>
    [DataField]
    public TimeSpan StallTime = TimeSpan.FromSeconds(10);

    /// <summary>How long one fire job may last before it gives it up.</summary>
    [DataField]
    public TimeSpan JobTime = TimeSpan.FromMinutes(2);

    /// <summary>
    /// How many times it may catch fire on one job before it gives it up. Each time it rolls it out and goes on, as
    /// walking past flames to the extinguisher is part of the job.
    /// </summary>
    [DataField]
    public int MaxBurns = 3;

    /// <summary>How long it waits before looking again for an extinguisher after finding none.</summary>
    [DataField]
    public TimeSpan NoToolRetry = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long its whole crew leaves an extinguisher or cabinet with no path to it, such as one whose front a table or
    /// a machine blocks, which won't change soon.
    /// </summary>
    [DataField]
    public TimeSpan NoPathSkip = TimeSpan.FromMinutes(5);

    /// <summary>Whether it puts an extinguisher taken from a wall cabinet back once the fire is out.</summary>
    [DataField]
    public bool ReturnTool = true;
}
