using System.Numerics;
using Content.Server.NPC.Events;
using Content.Server.NPC.Systems;
using Content.Shared.NPC;
using Content.Shared.Mobs;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>One squad: mobs of one group (<see cref="MobGroupKey"/>) that stand near each other.</summary>
public sealed class MobSquadGroup : MobGroupState<MobSquadHostile>
{
    /// <summary>From 0 to 1, from members left, health, gun balance, a leader and fleeing members.</summary>
    public float Confidence = 1f;

    /// <summary>The member that leads the squad (see <see cref="MobSquadSystem.ElectLeader"/>), or null for none.</summary>
    public EntityUid? Leader;

    /// <summary>A member that died with no ally near and has not been missed yet.</summary>
    public EntityUid? Missing;

    /// <summary>When the squad notices that member is gone.</summary>
    public TimeSpan MissingAt;

    /// <summary>True while the squad falls back in alternating waves.</summary>
    public bool Retreating;

    /// <summary>Which half of the members in contact moves during a retreat, 0 or 1.</summary>
    public int Wave;

    /// <summary>When the retreat waves next swap.</summary>
    public TimeSpan NextSwap;

    /// <summary>When a member last sensed a hostile.</summary>
    public TimeSpan LastContact;

    /// <summary>When the squad lost its previous leader, until it finds a successor.</summary>
    public TimeSpan? LeaderLostAt;

    /// <summary>True while the whole squad flees.</summary>
    public bool Routing;

    /// <summary>True once the squad has given up. It stays given up.</summary>
    public bool Surrendered;

    /// <summary>Members that left the squad crit, dead or gone. Those back on their feet don't count as down.</summary>
    public readonly HashSet<EntityUid> Down = new();

    /// <summary>Where the squad's rally stands (<see cref="MobSquadRetreatMode.Rally"/>).</summary>
    public MobSquadRallyPosture Rally;

    /// <summary>The member that called the rally and keeps it going.</summary>
    public EntityUid? RallyLeader;

    /// <summary>When the rally's current posture began.</summary>
    public TimeSpan RallySince;

    /// <summary>When a rally follower last had a hostile in sight.</summary>
    public TimeSpan RallyContact;

    /// <summary>When the squad last knew of a hostile during the rally.</summary>
    public TimeSpan RallyAware;

    /// <summary>The rally point.</summary>
    public EntityCoordinates RallyPoint = EntityCoordinates.Invalid;

    /// <summary>The members that follow the rally.</summary>
    public readonly HashSet<EntityUid> Followers = new();

    /// <summary>Each follower's place at the rally point.</summary>
    public readonly Dictionary<EntityUid, EntityCoordinates> Places = new();

    /// <summary>Places nobody holds yet, for a follower who joins late.</summary>
    public readonly List<EntityCoordinates> SparePlaces = new();

    /// <summary>Losses up to here went into a rally that has ended; the next takes fresh ones.</summary>
    public TimeSpan LossesSpent;

    /// <summary>When the squad may next try to call a rally.</summary>
    public TimeSpan NextRallyCall;
}

/// <summary>A hostile a squad member has seen.</summary>
public sealed class MobSquadHostile : MobGroupHostile
{
}

/// <summary>
/// The squad-wide settings, combined from every member's own each update. Retreat, rout and surrender go by the most
/// cautious member: the highest <see cref="MobSquadComponent.RetreatBelow"/>, <see cref="MobSquadComponent.RouteBelow"/>
/// and <see cref="MobSquadComponent.RecoverAbove"/>, the longest <see cref="MobSquadComponent.RetreatLinger"/> and
/// <see cref="MobSquadComponent.Memory"/>, and the lowest <see cref="MobSquadComponent.SurrenderShare"/>,
/// <see cref="MobSquadComponent.GroupSurrenderShare"/> and <see cref="MobSquadComponent.BreakShare"/>. The rest
/// (confidence weights, swap time, flankers, suppressors, lane spacing) are the members' mean. What a member does alone
/// (slots, rest, advancing) keeps its own.
/// </summary>
public struct MobSquadSettings : IMobGroupSettings<MobSquadComponent>
{
    public float RetreatBelow;
    public float RouteBelow;
    public float RecoverAbove;
    public float SurrenderShare;
    public float GroupSurrenderShare;
    public float BreakShare;
    public TimeSpan RetreatLinger;
    public TimeSpan Memory;
    public TimeSpan SwapTime;
    public float AliveWeight;
    public float HealthWeight;
    public float GunWeight;
    public float LeaderBonus;
    public float FleePenalty;
    public int Flankers;
    public int Suppressors;
    public float LaneSpacing;

    private float _swap;
    private float _flankers;
    private float _suppressors;

    /// <summary>The start of a fold: nothing yet, and no share to undercut.</summary>
    public static MobSquadSettings Seed => new()
    {
        SurrenderShare = float.MaxValue,
        GroupSurrenderShare = float.MaxValue,
        BreakShare = float.MaxValue,
    };

    public void Fold(MobSquadComponent squad)
    {
        RetreatBelow = MathF.Max(RetreatBelow, squad.RetreatBelow);
        RouteBelow = MathF.Max(RouteBelow, squad.RouteBelow);
        RecoverAbove = MathF.Max(RecoverAbove, squad.RecoverAbove);
        SurrenderShare = MathF.Min(SurrenderShare, squad.SurrenderShare);
        GroupSurrenderShare = MathF.Min(GroupSurrenderShare, squad.GroupSurrenderShare);
        BreakShare = MathF.Min(BreakShare, squad.BreakShare);
        if (squad.RetreatLinger > RetreatLinger)
            RetreatLinger = squad.RetreatLinger;
        if (squad.Memory > Memory)
            Memory = squad.Memory;

        _swap += (float) squad.SwapTime.TotalSeconds;
        AliveWeight += squad.AliveWeight;
        HealthWeight += squad.HealthWeight;
        GunWeight += squad.GunWeight;
        LeaderBonus += squad.LeaderBonus;
        FleePenalty += squad.FleePenalty;
        _flankers += squad.Flankers;
        _suppressors += squad.Suppressors;
        LaneSpacing += squad.LaneSpacing;
    }

    public void Finish(int count)
    {
        SwapTime = TimeSpan.FromSeconds(_swap / count);
        AliveWeight /= count;
        HealthWeight /= count;
        GunWeight /= count;
        LeaderBonus /= count;
        FleePenalty /= count;
        Flankers = (int) MathF.Round(_flankers / count);
        Suppressors = (int) MathF.Round(_suppressors / count);
        LaneSpacing /= count;
    }

}

public sealed partial class MobSquadSystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private MobGroupSystem _registry = default!;
    [Dependency] private MobInventorySystem _inventory = default!;
    [Dependency] private MobPatrolSystem _patrol = default!;
    [Dependency] private MobPullBackSystem _pullBack = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly TimeSpan GroupInterval = TimeSpan.FromSeconds(1);

    private readonly MobGroupRoster<MobSquadGroup> _roster = new();

    /// <summary>
    /// When each mob of a group went down, kept per group rather than per squad so one downed before it joined a
    /// squad still counts. One who is down again is not counted twice.
    /// </summary>
    private readonly Dictionary<MobGroupKey, Dictionary<EntityUid, TimeSpan>> _fallen = new();
    private readonly List<(EntityUid Uid, float Distance)> _contact = new();
    private readonly List<EntityUid> _forgotten = new();
    private TimeSpan _nextGroupUpdate;

    private void InitializeGroups()
    {
        SubscribeLocalEvent<MobSquadComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<MobSquadComponent, NPCSteeringEvent>(OnSteering);
        SubscribeLocalEvent<MobSquadComponent, MobGroupChangedEvent>(OnGroupChanged);
        SubscribeLocalEvent<MobSquadComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<MobSquadComponent, MobSenseHostilesEvent>(OnSenseHostiles);
        SubscribeLocalEvent<MobSquadComponent, MobSensedHostilesEvent>(OnSensedHostiles);
    }

    private void OnStartup(Entity<MobSquadComponent> ent, ref ComponentStartup args)
    {
        _registry.Track(ent);
        _roster.Joining.Add(ent);
    }

    /// <summary>Moves a member whose group changed, as by a new faction or post, to a squad of its new group.</summary>
    private void OnGroupChanged(Entity<MobSquadComponent> ent, ref MobGroupChangedEvent args)
    {
        Leave(ent);
        _roster.Joining.Add(ent);
    }

    /// <summary>Puts a member that recovered from being downed back into a squad; the update dropped it while down.</summary>
    private void OnMobState(Entity<MobSquadComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
        {
            if (_registry.TryGetKey(ent, out var key))
                NoteFallen(key, ent, _timing.CurTime);
            return;
        }

        Leave(ent);
        _roster.Joining.Add(ent);
    }

    /// <summary>
    /// Makes the hostiles the squad has seen known to the member, where a member last saw them, then holds those out
    /// of sight for a follower of a holding rally.
    /// </summary>
    private void OnSenseHostiles(Entity<MobSquadComponent> ent, ref MobSenseHostilesEvent args)
    {
        RecallShared(ent, ref args);
        HoldForRally(ent, ref args);
    }

    private void RecallShared(Entity<MobSquadComponent> ent, ref MobSenseHostilesEvent args)
    {
        if (!TryGetGroup(ent, out var group) || group.Known.Count == 0 || !TryComp<MobSensesComponent>(ent, out var senses))
            return;

        var now = _timing.CurTime;
        foreach (var (hostile, known) in group.Known)
        {
            if (now - known.SeenAt > ent.Comp.Memory
                || !known.Position.IsValid(EntityManager)
                || !_senses.IsFighting(hostile)
                || _ai.IsAlly(ent, hostile))
                continue;

            _senses.Recall((ent, senses), hostile, known.Position, known.SeenAt, now, held: false);
        }
    }

    /// <summary>Adds what the member sees this pass to the squad's shared memory.</summary>
    private void OnSensedHostiles(Entity<MobSquadComponent> ent, ref MobSensedHostilesEvent args)
    {
        if (!TryGetGroup(ent, out var group))
            return;

        group.Remember(args.Known, args.Now, EntityManager);
    }

    /// <summary>
    /// Has the squad of a member that died with no ally near notice it is gone after its missing delay.
    /// </summary>
    public void Missed(EntityUid uid)
    {
        if (!TryGetGroup(uid, out var group)
            || !TryComp<MobSquadComponent>(uid, out var squad)
            || squad.MissingDelay <= TimeSpan.Zero)
            return;

        group.Missing = uid;
        group.MissingAt = _timing.CurTime + squad.MissingDelay;
    }

    /// <summary>Gets the squad the mob belongs to.</summary>
    public bool TryGetGroup(EntityUid uid, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out MobSquadGroup? group)
    {
        group = null;
        return TryComp<MobSquadComponent>(uid, out var squad) && _roster.TryGet(squad.Squad, out group);
    }

    /// <summary>The mob's role in its squad.</summary>
    public MobSquadRole GetRole(EntityUid uid)
    {
        return TryComp<MobSquadComponent>(uid, out var squad) ? squad.Role : MobSquadRole.None;
    }

    /// <summary>Squad confidence from 0 to 1, or one half for a mob in no squad.</summary>
    public float GetConfidence(EntityUid uid)
    {
        return TryGetGroup(uid, out var group) ? group.Confidence : 0.5f;
    }

    /// <summary>Whether the mob's squad is fleeing as a whole.</summary>
    public bool IsRouting(EntityUid uid)
    {
        return TryGetGroup(uid, out var group) && group.Routing;
    }

    /// <summary>
    /// Whether the mob may flee on its own morale or surrender: alone, in a squad of one, or in a squad that has lost
    /// more than its <see cref="MobSquadComponent.BreakShare"/> to crit or death.
    /// </summary>
    public bool MayBreak(EntityUid uid)
    {
        if (!TryGetGroup(uid, out var group) || group.Start < 2)
            return true;

        return IsBroken(group, Comp<MobSquadComponent>(uid).BreakShare);
    }

    private bool IsBroken(MobSquadGroup group, float share)
    {
        var down = 0;
        foreach (var member in group.Down)
        {
            if (TerminatingOrDeleted(member) || !_mobState.IsAlive(member))
                down++;
        }

        // Against the peak size: a member who splits off alive must not make the losses look worse.
        return down > share * Math.Max(group.Start, down + group.Members.Count);
    }

    /// <summary>Whether the mob's squad has surrendered as a whole.</summary>
    public bool IsSurrendered(EntityUid uid)
    {
        return TryGetGroup(uid, out var group) && group.Surrendered;
    }

    /// <summary>Whether the mob's squad lets it advance now.</summary>
    public bool AdvanceAllowed(EntityUid uid)
    {
        if (!TryComp<MobSquadComponent>(uid, out var squad) || !TryGetGroup(uid, out var group))
            return true;

        return !group.Retreating
            && squad.Role is not (MobSquadRole.Rest or MobSquadRole.FallBack)
            && group.Confidence >= squad.AdvanceAbove;
    }

    /// <summary>Whether the mob is hurt past its rest share or its gun is dry, so it sits the fight out.</summary>
    public bool NeedsRest(EntityUid uid)
    {
        var limit = CompOrNull<MobSquadComponent>(uid)?.RestHurt ?? 0.5f;
        return _ai.Hurt(uid) > limit || _inventory.IsDry(uid);
    }

    /// <summary>Takes the mob out of its squad and drops the squad once empty.</summary>
    private void Leave(Entity<MobSquadComponent> ent)
    {
        _roster.Joining.Remove(ent);
        if (_roster.TryGet(ent.Comp.Squad, out var group) && group.Leader == ent.Owner)
            Depose(group);

        _roster.Remove(ent.Comp.Squad, ent);

        ent.Comp.Squad = 0;
        ent.Comp.Role = MobSquadRole.None;
    }

    /// <summary>
    /// Puts the mob in a nearby squad of its group with room for it (<see cref="MobSquadComponent.MaxSize"/>), or starts
    /// a squad, so a large group splits into fireteams. A mob in no group joins none.
    /// </summary>
    private void Join(Entity<MobSquadComponent> ent)
    {
        if (!_registry.TryGetKey(ent, out var key))
            return;

        var position = _transform.GetMapCoordinates(ent);
        var cap = ent.Comp.MaxSize;
        foreach (var group in _roster.Groups.Values)
        {
            // A squad that gave up takes nobody in, or a fresh arrival would give up with it at first sight.
            if (group.Key != key
                || group.Surrendered
                || cap > 0 && group.Members.Count >= cap
                || !Near(group, position, ent.Comp.SquadRange))
                continue;

            Add(group, ent);
            return;
        }

        Add(_roster.Create(key), ent);
    }

    private static void Add(MobSquadGroup group, Entity<MobSquadComponent> ent)
    {
        MobGroupRoster<MobSquadGroup>.Add(group, ent);
        ent.Comp.Squad = group.Id;
    }

    /// <summary>
    /// Whether the squad's first member is within range of the position. Measured from one member, not any, so a
    /// squad can't chain across a whole map.
    /// </summary>
    private bool Near(MobSquadGroup group, MapCoordinates position, float range)
    {
        if (group.Members.Count == 0)
            return false;

        var at = _transform.GetMapCoordinates(group.Members[0]);
        return at.MapId == position.MapId && (at.Position - position.Position).Length() <= range;
    }

    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        if (now < _nextGroupUpdate)
            return;

        _nextGroupUpdate = now + GroupInterval;
        foreach (var uid in _roster.TakeJoining())
        {
            if (TryComp<MobSquadComponent>(uid, out var squad) && squad.Squad == 0 && _mobState.IsAlive(uid))
                Join((uid, squad));
        }

        foreach (var group in _roster.Groups.Values)
        {
            for (var i = group.Members.Count - 1; i >= 0; i--)
            {
                var member = group.Members[i];
                if (TryComp<MobSquadComponent>(member, out var squad) && _mobState.IsAlive(member))
                    continue;

                if (squad != null)
                {
                    squad.Squad = 0;
                    squad.Role = MobSquadRole.None;
                }

                NoteFallen(group.Key, member, now);
                group.Down.Add(member);
                group.Members.RemoveAt(i);
            }

            // A squad asleep skips its split, election and update, and one in low energy runs them less often.
            var awake = group.AnyAwake(EntityManager);
            var active = awake && !_ai.Dozing(group);
            // A leader who fell is no leader while the squad dozes either.
            if (group.Leader is { } led && !group.Members.Contains(led))
                Depose(group);

            if (active)
            {
                Split(group);
                ElectLeader(group);
            }

            if (group.Members.Count == 0)
            {
                _roster.MarkEmpty(group);
                continue;
            }

            if (active)
                UpdateGroup(group, now);

            if (group.Missing is not { } missing || now < group.MissingAt)
                continue;

            group.Missing = null;
            if (awake
                && now - group.LastContact > Comp<MobSquadComponent>(group.Members[0]).MissingDelay
                && _patrol.Unfound(missing))
                _bark.TryBark(group.Members[0], MobBarkKind.Missing, group.Members.Count);
        }

        _roster.DropEmpty();
    }

    /// <summary>
    /// Drops members that left the first member's map or strayed past twice the squad range, to join a squad where
    /// they are next update.
    /// </summary>
    private void Split(MobSquadGroup group)
    {
        if (group.Members.Count < 2)
            return;

        var lead = _transform.GetMapCoordinates(group.Members[0]);
        for (var i = group.Members.Count - 1; i >= 1; i--)
        {
            var member = group.Members[i];
            var squad = Comp<MobSquadComponent>(member);
            var at = _transform.GetMapCoordinates(member);
            if (at.MapId == lead.MapId && (at.Position - lead.Position).Length() <= squad.SquadRange * 2f)
                continue;

            if (group.Leader == member)
                Depose(group);

            group.Members.RemoveAt(i);
            squad.Squad = 0;
            squad.Role = MobSquadRole.None;
            _roster.Joining.Add(member);
        }
    }

    /// <summary>
    /// Keeps the squad's leader: a member that leads by its own <see cref="MobLeaderComponent"/>, else the one already
    /// elected while it is a living member, else, when any member elects leaders
    /// (<see cref="MobSquadComponent.ElectLeader"/>), the healthiest member, the longest in the squad on a tie. An
    /// elected leader gets a <see cref="MobLeaderComponent"/> from its own squad settings, which its squad takes back
    /// when it falls, leaves or is outranked. Its death hits its allies' morale before a successor takes over.
    /// </summary>
    private void ElectLeader(MobSquadGroup group)
    {
        var chosen = PickLeader(group);
        if (chosen == group.Leader)
            return;

        Depose(group);
        if (chosen is not { } leader)
            return;

        var natural = HasComp<MobLeaderComponent>(leader);
        if (!natural && group.LeaderLostAt is { } lost
            && _timing.CurTime - lost < Comp<MobSquadComponent>(leader).Succession)
            return;

        group.Leader = leader;
        group.LeaderLostAt = null;
        if (natural)
            return;

        var squad = Comp<MobSquadComponent>(leader);
        var comp = EnsureComp<MobLeaderComponent>(leader);
        comp.Steady = squad.LeaderSteady;
        comp.DeathPenalty = squad.LeaderDeathPenalty;
        if (squad.LeaderTrait is { } trait && _proto.TryIndex(trait, out var prototype)
            && prototype.Components.TryGetValue("MobLeader", out var entry)
            && entry.Component is MobLeaderComponent settings)
        {
            comp.Range = settings.Range;
            comp.Steady = settings.Steady;
            comp.DeathPenalty = settings.DeathPenalty;
            comp.Enrage = settings.Enrage;
        }

        comp.Elected = true;
    }

    /// <summary>Who should lead the squad of living members now; see <see cref="ElectLeader"/>.</summary>
    private EntityUid? PickLeader(MobSquadGroup group)
    {
        var elects = false;
        EntityUid? healthiest = null;
        var best = float.MaxValue;
        foreach (var member in group.Members)
        {
            if (TryComp<MobLeaderComponent>(member, out var own) && !own.Elected)
                return member;

            var squad = Comp<MobSquadComponent>(member);
            elects |= squad.ElectLeader && group.Members.Count >= squad.ElectMinSize;
            var hurt = _ai.Hurt(member);
            if (hurt < best)
            {
                best = hurt;
                healthiest = member;
            }
        }

        if (!elects)
            return null;

        return group.Leader is { } kept && group.Members.Contains(kept) && _mobState.IsAlive(kept) ? kept : healthiest;
    }

    /// <summary>Ends the squad's leadership, taking back an elected leader's <see cref="MobLeaderComponent"/>.</summary>
    private void Depose(MobSquadGroup group)
    {
        if (group.Leader is { } old
            && !TerminatingOrDeleted(old)
            && TryComp<MobLeaderComponent>(old, out var comp)
            && comp.Elected)
            RemComp(old, comp);

        if (group.Leader != null)
            group.LeaderLostAt = _timing.CurTime;
        group.Leader = null;
    }

    /// <summary>
    /// Starts or ends a squad rout once the squad is broken, and makes it surrender once
    /// <see cref="MobSquadComponent.GroupSurrenderShare"/> of its members have and none of the rest can still fight.
    /// The leader's surrender alone doesn't.
    /// </summary>
    private void UpdateBreak(MobSquadGroup group, in MobSquadSettings lead, TimeSpan now, bool contact,
        int fleeing, int surrendered)
    {
        var count = group.Members.Count;
        if (!group.Surrendered
            && surrendered > 0
            && surrendered >= lead.GroupSurrenderShare * count
            && !AnyFighting(group))
        {
            group.Surrendered = true;
            group.Routing = false;
            _bark.TryBark(group.Members[0], MobBarkKind.GroupSurrender);
            return;
        }

        if (group.Surrendered)
            return;

        if (!group.Routing
            && contact
            && IsBroken(group, lead.BreakShare)
            && (group.Confidence < lead.RouteBelow || fleeing + surrendered >= lead.SurrenderShare * count))
        {
            group.Routing = true;
            _bark.TryBark(group.Members[0], MobBarkKind.Rout);
        }
        else if (group.Routing
            && (group.Confidence >= lead.RecoverAbove || now - group.LastContact > lead.RetreatLinger))
        {
            group.Routing = false;
        }
    }

    /// <summary>Whether a member is still up and has not given up.</summary>
    private bool AnyFighting(MobSquadGroup group)
    {
        foreach (var member in group.Members)
        {
            if (_senses.IsFighting(member))
                return true;
        }

        return false;
    }

    /// <summary>Drops shared sightings older than the longest member memory, and hostiles no longer fighting.</summary>
    private void PruneKnown(MobSquadGroup group, TimeSpan now, TimeSpan memory)
    {
        if (group.Known.Count == 0)
            return;

        group.CollectStale(now, memory, _senses, _forgotten);
        foreach (var hostile in _forgotten)
        {
            group.Known.Remove(hostile);
        }
    }

    /// <summary>Recomputes the squad's confidence, retreat and roles from the combined settings.</summary>
    private void UpdateGroup(MobSquadGroup group, TimeSpan now)
    {
        var lead = MobGroupSettings.Combine<MobSquadComponent, MobSquadSettings>(EntityManager, group.Members,
            MobSquadSettings.Seed);
        PruneKnown(group, now, lead.Memory);
        var hurt = 0f;
        var guns = 0f;
        var hostileGuns = 0;
        var fleeing = 0;
        var surrendered = 0;
        var leader = group.Leader != null;
        var axis = Vector2.Zero;
        var known = 0;
        _contact.Clear();
        foreach (var member in group.Members)
        {
            hurt += _ai.Hurt(member);
            // A gun counts for less as its ammo runs down, so a squad short of ammo falls back sooner.
            if (_combat.HasGun(member) && !_combat.HasEmptyGun(member))
            {
                guns += _inventory.GetAmmoState(member) switch
                {
                    MobAmmoState.Plenty => 1f,
                    MobAmmoState.Low => Comp<MobSquadComponent>(member).LowAmmoGun,
                    _ => Comp<MobSquadComponent>(member).LastAmmoGun,
                };
            }

            if (TryComp<MobMoraleComponent>(member, out var morale) && !morale.LastStand)
            {
                if (morale.State == MobMoraleState.Flee)
                    fleeing++;
                else if (morale.State == MobMoraleState.Surrender)
                    surrendered++;
            }

            if (!TryComp<MobSensesComponent>(member, out var senses))
                continue;

            known += senses.Hostiles;
            if (senses.Hostile == null)
                continue;

            hostileGuns = Math.Max(hostileGuns, senses.Guns);
            _contact.Add((member, senses.HostileDistance));
            var own = _transform.GetMapCoordinates(member);
            var hostileAt = _ai.ToMap(senses.HostilePosition);
            if (hostileAt.MapId == own.MapId)
                axis += own.Position - hostileAt.Position;
        }

        var count = group.Members.Count;
        var strength = guns + hostileGuns <= 0f ? 1f : guns / (guns + hostileGuns);
        group.Confidence = Math.Clamp(lead.AliveWeight * count / Math.Max(1, group.Start)
            + lead.HealthWeight * (1f - hurt / count)
            + lead.GunWeight * strength
            + (leader ? lead.LeaderBonus : 0f)
            - lead.FleePenalty * (fleeing + surrendered), 0f, 1f);

        var contact = _contact.Count > 0;
        if (contact)
            group.LastContact = now;

        UpdateBreak(group, lead, now, contact, fleeing, surrendered);

        // A squad that rallies never falls back in waves; while it holds, nobody takes a role that sends it off.
        if (UpdateRally(group, lead, now, contact, out var rallyMode) && group.Rally == MobSquadRallyPosture.Hold)
        {
            group.Retreating = false;
            ClearRoles(group);
            return;
        }

        if (rallyMode)
            group.Retreating = false;
        else if (!group.Retreating && contact && count >= 2 && group.Confidence < lead.RetreatBelow)
        {
            group.Retreating = true;
            group.Wave = 0;
            group.NextSwap = now + lead.SwapTime;
            foreach (var member in group.Members)
            {
                _ai.Log(member, MobDecisionKind.Retreat, null, group.Confidence);
            }
        }
        else if (group.Retreating
            && (group.Confidence >= lead.RecoverAbove || known == 0 || now - group.LastContact > lead.RetreatLinger))
        {
            group.Retreating = false;
        }

        if (group.Retreating)
        {
            AssignRetreat(group, lead, now);
            return;
        }

        if (!contact)
        {
            ClearRoles(group);
            return;
        }

        axis = axis.LengthSquared() > 0.01f ? Vector2.Normalize(axis) : Vector2.UnitX;
        _contact.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        AssignRoles(group, lead, axis);
    }

    /// <summary>Takes every member's squad role away.</summary>
    private void ClearRoles(MobSquadGroup group)
    {
        foreach (var member in group.Members)
        {
            Comp<MobSquadComponent>(member).Role = MobSquadRole.None;
        }
    }

    /// <summary>Falls the squad back, with members in contact in two waves that take turns to move and cover.</summary>
    private void AssignRetreat(MobSquadGroup group, in MobSquadSettings lead, TimeSpan now)
    {
        if (now >= group.NextSwap)
        {
            group.Wave = 1 - group.Wave;
            group.NextSwap = now + lead.SwapTime;
        }

        var index = 0;
        foreach (var member in group.Members)
        {
            var squad = Comp<MobSquadComponent>(member);
            var inContact = InContact(member);
            // A member that can't get away covers instead of turning its back.
            var moving = (!inContact || index++ % 2 == group.Wave) && !_pullBack.MustStay(member);
            var role = moving ? MobSquadRole.FallBack : MobSquadRole.Cover;
            if (role == MobSquadRole.Cover && squad.Role != MobSquadRole.Cover)
                Suppress(member, lead.SwapTime);

            squad.Role = role;
        }
    }

    private bool InContact(EntityUid member)
    {
        foreach (var (uid, _) in _contact)
        {
            if (uid == member)
                return true;
        }

        return false;
    }

    /// <summary>Gives members in contact, nearest first, their roles and spaces the line across the axis.</summary>
    private void AssignRoles(MobSquadGroup group, in MobSquadSettings lead, Vector2 axis)
    {
        var flankers = 0;
        var suppressors = 0;
        var line = _line;
        line.Clear();
        var side = 1;
        foreach (var member in group.Members)
        {
            var squad = Comp<MobSquadComponent>(member);
            if (!InContact(member))
                squad.Role = MobSquadRole.None;
        }

        for (var i = 0; i < _contact.Count; i++)
        {
            var member = _contact[i].Uid;
            var squad = Comp<MobSquadComponent>(member);
            squad.LineAxis = axis;
            if (NeedsRest(member))
            {
                squad.Role = MobSquadRole.Rest;
                continue;
            }

            var keepFlank = squad.Role == MobSquadRole.Flank && flankers < lead.Flankers;
            if (i > 0 && (keepFlank || flankers < lead.Flankers && squad.Role != MobSquadRole.Suppress))
            {
                squad.Role = MobSquadRole.Flank;
                squad.FlankSide = side;
                side = -side;
                flankers++;
                continue;
            }

            if (i > 0 && suppressors < lead.Suppressors && _inventory.GetAmmoState(member) < MobAmmoState.Last)
            {
                squad.Role = MobSquadRole.Suppress;
                suppressors++;
                continue;
            }

            squad.Role = MobSquadRole.Line;
            line.Add(squad);
        }

        for (var i = 0; i < line.Count; i++)
        {
            line[i].LaneOffset = (i - (line.Count - 1) / 2f) * lead.LaneSpacing;
        }

        line.Clear();
    }

    /// <summary>The line members <see cref="AssignRoles"/> spaces, reused between calls.</summary>
    private readonly List<MobSquadComponent> _line = new();

    /// <summary>Each squad's member positions this tick, so steering reads each member's position once a tick.</summary>
    private readonly Dictionary<MobSquadGroup, List<(EntityUid Uid, Vector2 Position)>> _steerPositions = new();

    private readonly Stack<List<(EntityUid Uid, Vector2 Position)>> _spareSteerPositions = new();

    private GameTick _steerTick;

    /// <summary>Keeps a walking member from treading on the heels of a squad member ahead of it.</summary>
    private void OnSteering(Entity<MobSquadComponent> ent, ref NPCSteeringEvent args)
    {
        var gap = ent.Comp.FollowGap;
        if (gap <= 0f || !TryGetGroup(ent, out var group) || group.Members.Count < 2)
            return;

        var gapSquared = gap * gap;
        foreach (var (other, position) in SteerPositions(group))
        {
            if (other == ent.Owner)
                continue;

            var to = position - args.WorldPosition;
            var lengthSquared = to.LengthSquared();
            if (lengthSquared <= 0.0001f || lengthSquared > gapSquared)
                continue;

            var distance = MathF.Sqrt(lengthSquared);
            var dir = args.OffsetRotation.RotateVec(to / distance);
            var weight = 1f - distance / gap;
            for (var i = 0; i < SharedNPCSteeringSystem.InterestDirections; i++)
            {
                var result = Vector2.Dot(dir, NPCSteeringSystem.Directions[i]) * weight;
                if (result > 0f)
                    args.Steering.Danger[i] = MathF.Max(args.Steering.Danger[i], result);
            }
        }
    }

    /// <summary>The squad's member positions, read once a tick: steering runs before physics moves anyone.</summary>
    private List<(EntityUid Uid, Vector2 Position)> SteerPositions(MobSquadGroup group)
    {
        if (_timing.CurTick != _steerTick)
        {
            _steerTick = _timing.CurTick;
            foreach (var list in _steerPositions.Values)
            {
                list.Clear();
                _spareSteerPositions.Push(list);
            }

            _steerPositions.Clear();
        }

        if (_steerPositions.TryGetValue(group, out var positions))
            return positions;

        positions = _spareSteerPositions.TryPop(out var spare) ? spare : new List<(EntityUid Uid, Vector2 Position)>();
        foreach (var member in group.Members)
        {
            if (!TerminatingOrDeleted(member))
                positions.Add((member, _transform.GetWorldPosition(member)));
        }

        _steerPositions[group] = positions;
        return positions;
    }
}
