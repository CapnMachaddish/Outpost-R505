using Content.Server._WG.Dormancy;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.NpcCrew;
using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Decides which crew must keep thinking with no player nearby, answering the NPC sleep pass
/// (<see cref="NPCStayAwakeEvent"/>). Flying, gunnery, radio, alerts and boarding detection run in their own systems,
/// so a crewman at its station with nothing to react to can sleep.
/// </summary>
public sealed partial class WGCrewSleepSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private WGCrewSystem _crew = default!;
    [Dependency] private WGCrewAlertSystem _alerts = default!;
    [Dependency] private WGCrewSecuritySystem _security = default!;
    [Dependency] private WGCrewWorkSystem _work = default!;
    [Dependency] private WGCrewFireSystem _fire = default!;
    [Dependency] private MobEvaSystem _eva = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobAggroSystem _aggro = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private WGDormancySystem _dormancy = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private bool _sleepIdle;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, NpcCrewCVars.SleepIdle, value => _sleepIdle = value, true);
        SubscribeLocalEvent<WGCrewComponent, NPCStayAwakeEvent>(OnStayAwake);
    }

    private void OnStayAwake(Entity<WGCrewComponent> ent, ref NPCStayAwakeEvent args)
    {
        switch (WakeOf(ent))
        {
            case WGCrewWake.Full:
                args.StaysAwake = true;
                break;
            case WGCrewWake.Unhurried:
                args.Unhurried = true;
                break;
        }
    }

    /// <summary>Whether this NPC is crew that has to stay awake whatever the distance to the nearest player.</summary>
    public bool StaysAwake(EntityUid uid) => WakeOf(uid) != WGCrewWake.None;

    /// <summary>
    /// Whether this NPC is crew that has to stay awake with no player near, and how fast it must think: at full rate
    /// for a fight, an order, bad air or a station to man, or unhurried for a chore or a walk back to its post.
    /// </summary>
    public WGCrewWake WakeOf(EntityUid uid)
    {
        if (!TryComp<WGCrewComponent>(uid, out var crew) || !crew.KeepActive)
            return WGCrewWake.None;
        if (!_sleepIdle)
            return WGCrewWake.Full;

        // A camp or wreck crew on planet ground no player is near has no one to work for.
        if (!_dormancy.IsActive(uid))
            return WGCrewWake.None;

        // Numob has it after a hostile, or it is under orders; standing down needs no thought.
        if (_senses.Sense(uid) is { Hostile: not null }
            || _commands.Kind(uid) is not (MobCommandKind.None or MobCommandKind.StandDown))
            return WGCrewWake.Full;

        // Still on the way to the shuttle console or the gunnery console.
        if (crew.Duty == WGCrewDuties.Pilot && TryComp<WGPilotDutyComponent>(uid, out var pilot) && !pilot.AtHelm
            || crew.Duty == WGCrewDuties.Gunnery && TryComp<WGGunnerDutyComponent>(uid, out var gunner) && !gunner.AtConsole)
            return WGCrewWake.Full;

        var xform = Transform(uid);
        var home = _crew.HomeGrid(uid, crew);
        if (_fire.HasJob(uid) || home is { } ship && (_alerts.IsAlerted(ship, crew.Group) || _fire.NeedsFirefighter(uid, ship))
            || _security.HasThreat(uid) || _eva.OnErrand(uid)
            || _aggro.HasAnyGrudge(uid) || InBadAir(uid, xform))
            return WGCrewWake.Full;

        return HasChore(uid, crew, home, xform) ? WGCrewWake.Unhurried : WGCrewWake.None;
    }

    /// <summary>
    /// Whether the crewman stands in air it has to walk out of. One kitted out or immune to it may stay.
    /// </summary>
    private bool InBadAir(EntityUid uid, TransformComponent xform)
    {
        return !HasComp<WGCrewVoidKitComponent>(uid) && !_eva.IsImmune(uid)
            && !_eva.InBreathableAir(uid, CompOrNull<MobEvaComponent>(uid)?.FoulAir ?? 1f, xform);
    }

    /// <summary>Whether the crewman is away from its ship or post, or has work, a patient, a meal or clothes to see to.</summary>
    private bool HasChore(EntityUid uid, WGCrewComponent crew, EntityUid? home, TransformComponent xform)
    {
        if (home == null || xform.GridUid != home)
            return true;

        // Off the spot the HTN wants it at, it walks there before it rests. Pilots and gunners work from their console.
        if (crew.Duty != WGCrewDuties.Pilot && crew.Duty != WGCrewDuties.Gunnery && TryComp<HTNComponent>(uid, out var htn)
            && htn.Blackboard.TryGetValue<EntityCoordinates>(WGCrewSystem.PostKey, out var post, EntityManager)
            && !TerminatingOrDeleted(post.EntityId) && !_transform.InRange(xform.Coordinates, post, crew.PostRange + 1f))
            return true;

        // A medic can be assigned a patient while asleep at their post.
        return _work.HomeGrid(uid) != null || CompOrNull<WGCrewMedicComponent>(uid)?.Patient != null
            || EntityManager.System<WGCrewChefSystem>().HasJob(uid)
            || HasComp<WGCrewOutfitComponent>(uid) && EntityManager.System<WGCrewOutfitSystem>().TryFindPiece(uid, out _, out _, out _);
    }
}

/// <summary>Whether a crewman with no player near has to think, and how fast.</summary>
public enum WGCrewWake : byte
{
    /// <summary>Nothing to do: it may sleep.</summary>
    None,

    /// <summary>A chore or a walk, which low energy's slower thinking does as well.</summary>
    Unhurried,

    /// <summary>A fight, an order, bad air or a station to man.</summary>
    Full,
}
