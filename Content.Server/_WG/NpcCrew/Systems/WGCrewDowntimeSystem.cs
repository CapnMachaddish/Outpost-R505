using Content.Server._WG.CrewBarks;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.Numob;
using Content.Server._WG.ShipCommand;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Player;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Breaks for roster crew between duties. When a break comes up is numob's one break scheduler
/// (<see cref="MobWorkBoardSystem"/>, through the <see cref="MobWorkerComponent"/> a staffed crewman gets) and what it does
/// on one is numob's needs tree (<c>WGNumobNeedsCompound</c>). This system only adds the crew's own vetoes: Code Green,
/// nothing else on, at home, and one of each role away at a time.
/// </summary>
public sealed partial class WGCrewDowntimeSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private MobWorkBoardSystem _board = default!;
    [Dependency] private WGCrewWeaponSystem _weapons = default!;
    [Dependency] private WGCrewReadinessSystem _readiness = default!;
    [Dependency] private WGCrewBarkSystem _barks = default!;
    [Dependency] private MobJobSystem _mobJobs = default!;

    /// <summary>A crewman's shortest time between breaks, and the most added to it at random.</summary>
    private static readonly TimeSpan Shift = TimeSpan.FromMinutes(8);
    private static readonly TimeSpan ShiftJitter = TimeSpan.FromMinutes(8);

    /// <summary>A crew break that has gone on this long is over, wherever it got to.</summary>
    private static readonly TimeSpan MaxBreak = TimeSpan.FromMinutes(5);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGShipPostStaffedEvent>(OnStaffed);
        SubscribeLocalEvent<WGCrewComponent, MobBreakAttemptEvent>(OnBreakAttempt);
        SubscribeLocalEvent<WGCrewComponent, MobBreakStartedEvent>(OnBreakStarted);
    }

    /// <summary>Roster crew take breaks, except at the shuttle console and the guns. Crew make no civilian rounds.</summary>
    private void OnStaffed(ref WGShipPostStaffedEvent ev)
    {
        if (!TryComp<WGCrewComponent>(ev.Mob, out var crew) || crew.Duty is WGCrewDuties.Pilot or WGCrewDuties.Gunnery)
            return;

        var worker = EnsureComp<MobWorkerComponent>(ev.Mob);
        worker.Shift = Shift;
        worker.ShiftJitter = ShiftJitter;
        worker.Break = MaxBreak;
        worker.Rounds = false;
    }

    /// <summary>Whether a crewman is on a break.</summary>
    public bool OnBreak(EntityUid uid) => _board.OnBreak(uid);

    /// <summary>Calls a crewman's break off where it stands.</summary>
    public void EndBreak(EntityUid uid) => _board.EndBreak(uid);

    private void OnBreakAttempt(Entity<WGCrewComponent> ent, ref MobBreakAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        var xform = Transform(ent);
        if (!Free(ent, ent.Comp, xform) || !args.Ongoing && RoleAway(ent, ent.Comp, xform.GridUid))
            args.Cancelled = true;
    }

    private void OnBreakStarted(Entity<WGCrewComponent> ent, ref MobBreakStartedEvent args)
    {
        _barks.Bark(ent.Owner, WGCrewBark.Break);
    }

    /// <summary>Whether it has nothing better to do than a break: Code Green, no fight, no job, no patient, no pest.</summary>
    private bool Free(EntityUid uid, WGCrewComponent crew, TransformComponent xform)
    {
        return _mobs.IsAlive(uid) && !HasComp<ActorComponent>(uid)
            && crew.Post?.EntityId is { } home && xform.GridUid == home
            && _readiness.Readiness(home) == WGCrewReadiness.Normal
            && !_weapons.HasLiveThreat(uid) && !_mobJobs.TryGetActiveJob(uid, out _, out _)
            && CompOrNull<WGCrewPestHunterComponent>(uid)?.Target == null
            && (CompOrNull<WGCrewBartenderComponent>(uid) is not { } bar || bar.Queue.Count == 0)
            && !_mobJobs.Unsettled(uid);
    }

    /// <summary>Whether another crewman of its role on its ship is already on a break: one away at a time.</summary>
    private bool RoleAway(EntityUid uid, WGCrewComponent crew, EntityUid? home)
    {
        var others = EntityQueryEnumerator<MobWorkerComponent, WGCrewComponent>();
        while (others.MoveNext(out var other, out var worker, out var otherCrew))
        {
            if (other != uid && worker.BreakStarted != TimeSpan.Zero && otherCrew.Role == crew.Role
                && otherCrew.Post?.EntityId == home)
                return true;
        }

        return false;
    }
}
