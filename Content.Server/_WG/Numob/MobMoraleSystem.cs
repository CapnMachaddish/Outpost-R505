using Content.Server.Chat.Systems;
using Content.Shared._WG.Numob;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.GameTicking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Works out each mob's morale and the state it leads to: steady, cover, regroup or flee. It owns fleeing: a squad rout,
/// a hive withdrawal and a wary mob's flight (<see cref="MobWarySystem.IsFleeing"/>) all send the mob through its flee state.
/// </summary>
public sealed partial class MobMoraleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private MobBarkSystem _bark = default!;
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobInventorySystem _inventory = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobSquadSystem _squad = default!;
    [Dependency] private MobHiveSystem _hive = default!;
    [Dependency] private MobWarySystem _wary = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private MobCoverSystem _cover = default!;
    [Dependency] private MobPullBackSystem _pullBack = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly TimeSpan LeaderInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan AssessInterval = TimeSpan.FromSeconds(0.25);

    private const string SurrenderEmote = "WGNumobSurrender";

    private readonly HashSet<Entity<MobMoraleComponent>> _nearby = new();

    /// <summary>Each group's leaders, so a member looks for a steadying leader among them alone.</summary>
    private readonly Dictionary<MobGroupKey, List<EntityUid>> _leaders = new();

    /// <summary>The group each leader is listed under.</summary>
    private readonly Dictionary<EntityUid, MobGroupKey> _leaderKeys = new();
    private float _deathRange;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobMoraleComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<MobLeaderComponent, ComponentStartup>(OnLeaderStartup);
        SubscribeLocalEvent<MobLeaderComponent, ComponentShutdown>(OnLeaderShutdown);
        SubscribeLocalEvent<MobLeaderComponent, MobGroupChangedEvent>(OnLeaderGroupChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<MobMoraleComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MobMoraleComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<MobMoraleComponent, MobNearMissEvent>(OnNearMiss);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);

        UpdatesAfter.Add(typeof(MobSensesSystem));
        UpdatesAfter.Add(typeof(MobWarySystem));
    }

    /// <summary>Reassesses each awake mob's morale on its own clock, so preconditions only read the state.</summary>
    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobMoraleComponent, ActiveNPCComponent, NumobComponent>();
        while (query.MoveNext(out var uid, out var morale, out _, out var ai))
        {
            if (!ai.Live || now < morale.NextAssess)
                continue;

            morale.NextAssess = now + _ai.Pace(uid, AssessInterval);
            Reassess(uid, morale);
        }
    }

    /// <summary>Tracks a leader in its group, where the members it steadies look for it.</summary>
    private void OnLeaderStartup(Entity<MobLeaderComponent> ent, ref ComponentStartup args)
    {
        _groups.Track(ent);
        if (_groups.TryGetKey(ent, out var key))
            ListLeader(ent, key);
    }

    private void OnLeaderShutdown(Entity<MobLeaderComponent> ent, ref ComponentShutdown args)
    {
        UnlistLeader(ent);
        _groups.Untrack(ent);
    }

    private void OnLeaderGroupChanged(Entity<MobLeaderComponent> ent, ref MobGroupChangedEvent args)
    {
        UnlistLeader(ent);
        if (args.New is { } key)
            ListLeader(ent, key);
    }

    private void ListLeader(EntityUid uid, MobGroupKey key)
    {
        if (!_leaders.TryGetValue(key, out var leaders))
            _leaders[key] = leaders = new List<EntityUid>();

        leaders.Add(uid);
        _leaderKeys[uid] = key;
    }

    private void UnlistLeader(EntityUid uid)
    {
        if (!_leaderKeys.Remove(uid, out var key) || !_leaders.TryGetValue(key, out var leaders))
            return;

        leaders.Remove(uid);
        if (leaders.Count == 0)
            _leaders.Remove(key);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _leaders.Clear();
        _leaderKeys.Clear();
    }

    private void OnStartup(Entity<MobMoraleComponent> ent, ref ComponentStartup args)
    {
        _deathRange = MathF.Max(_deathRange, ent.Comp.AllyDeathRange);
    }

    private void OnShutdown(Entity<MobMoraleComponent> ent, ref ComponentShutdown args)
    {
        RemComp<MobMoraleSignalComponent>(ent);
    }

    private void OnDamageChanged(Entity<MobMoraleComponent> ent, ref DamageChangedEvent args)
    {
        if (!_ai.Running || !args.DamageIncreased || !_ai.TryAttacker(ent.Owner, args.Origin, out _))
            return;

        AddSuppression(ent.Comp, ent.Comp.DamageGain);
        _pullBack.NoteHit(ent);
        if (ent.Comp.State >= MobMoraleState.Flee && !ent.Comp.LastStand && ent.Comp.LastStandHits > 0)
            CountLastStandHit(ent);
    }

    /// <summary>Counts a hit on a fleeing or surrendered mob, and starts its last stand once enough land.</summary>
    private void CountLastStandHit(Entity<MobMoraleComponent> ent)
    {
        var now = _timing.CurTime;
        if (ent.Comp.FleeHits == 0 || now - ent.Comp.FleeHitsAt > ent.Comp.LastStandWindow)
        {
            ent.Comp.FleeHits = 0;
            ent.Comp.FleeHitsAt = now;
        }

        ent.Comp.FleeHits++;
        if (ent.Comp.FleeHits < ent.Comp.LastStandHits)
            return;

        ent.Comp.LastStand = true;
        ent.Comp.Suppression = 0f;
        ent.Comp.State = MobMoraleState.Steady;
        ent.Comp.StateSince = now;
        RemComp<MobMoraleSignalComponent>(ent);
        _bark.TryBark(ent, MobBarkKind.LastStand);
        _ai.Log(ent, MobDecisionKind.Morale, null, (float) MobMoraleState.Steady);
    }

    private void OnNearMiss(Entity<MobMoraleComponent> ent, ref MobNearMissEvent args)
    {
        AddSuppression(ent.Comp, ent.Comp.NearMissGain);
    }

    /// <summary>Hits the morale of allies that see a mob go down, or rallies them for an enraging leader.</summary>
    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            RemComp<MobMoraleSignalComponent>(args.Target);

        if (!_ai.Running || args.OldMobState != MobState.Alive)
            return;

        var now = _timing.CurTime;
        var fallen = _transform.GetMapCoordinates(args.Target);
        if (HasComp<NumobComponent>(args.Target))
            _cover.RecordDeath(args.Target);

        TryComp<MobLeaderComponent>(args.Target, out var leader);
        var left = 0;
        EntityUid? witness = null;
        EntityUid? rallier = null;
        _nearby.Clear();
        // Zero until a mob with morale has started: nobody can witness the death.
        var range = MathF.Max(_deathRange, leader?.Range ?? 0f);
        if (range > 0f)
            _lookup.GetEntitiesInRange(fallen, range, _nearby);
        foreach (var (uid, morale) in _nearby)
        {
            if (uid == args.Target)
                continue;

            var xform = Transform(uid);
            var position = _transform.GetWorldPosition(xform);
            if ((position - fallen.Position).Length() > MathF.Max(morale.AllyDeathRange, leader?.Range ?? 0f))
                continue;

            if (!_mobState.IsAlive(uid) || !_ai.IsAlly(uid, args.Target))
                continue;

            left++;
            if (!_senses.CanSee(new(position, xform.MapID), fallen))
                continue;

            // Witnesses can investigate the scene without learning the unseen attacker's position.
            if (_senses.Sense(uid) is { Hostile: null } && !HasComp<MobWaryComponent>(uid))
                _senses.Alert(uid, fallen, MobAlertKind.Quiet);
            var residual = GetDeathPenalty(morale, now);
            morale.NextLeaderCheck = now;
            morale.DeathPenaltyAt = now;
            witness ??= uid;
            if (leader is { Enrage: true })
            {
                morale.Suppression = 0f;
                morale.DeathPenalty = -leader.DeathPenalty;
                morale.RallyUntil = now + morale.RallyTime;
                continue;
            }

            AddSuppression(morale, morale.AllyDeathGain);
            morale.DeathPenalty = residual + (leader?.DeathPenalty ?? morale.AllyDeathPenalty);
            if (rallier == null && HasComp<MobLeaderComponent>(uid))
                rallier = uid;
        }

        _nearby.Clear();
        if (witness != null && leader != null)
            _bark.TryBark(witness.Value, MobBarkKind.LeaderDown, left);
        else if (rallier != null)
            _bark.TryBark(rallier.Value, MobBarkKind.Rally, left);
        else if (witness != null)
        {
            left = SquadLeft(witness.Value, args.Target) ?? left;
            _bark.TryBark(witness.Value, left == 1 ? MobBarkKind.LastStanding : MobBarkKind.ManDown, left);
        }
    }

    /// <summary>How many living members the mob's squad has besides the fallen one, or null without a squad.</summary>
    private int? SquadLeft(EntityUid uid, EntityUid fallen)
    {
        if (!_squad.TryGetGroup(uid, out var group))
            return null;

        var count = 0;
        foreach (var member in group.Members)
        {
            if (member != fallen && _mobState.IsAlive(member))
                count++;
        }

        return count;
    }

    private void AddSuppression(MobMoraleComponent morale, float amount)
    {
        var now = _timing.CurTime;
        morale.Suppression = MathF.Min(1f, GetSuppression(morale, now) + amount);
        morale.SuppressionAt = now;
    }

    /// <summary>Suppression after it has decayed since its hold ended.</summary>
    private static float GetSuppression(MobMoraleComponent morale, TimeSpan now)
    {
        var elapsed = (float) (now - morale.SuppressionAt - morale.SuppressionHold).TotalSeconds;
        if (elapsed <= 0f)
            return morale.Suppression;

        return MathF.Max(0f, morale.Suppression - morale.SuppressionDecay * elapsed);
    }

    /// <summary>The ally death penalty, fading to nothing over the death memory.</summary>
    private static float GetDeathPenalty(MobMoraleComponent morale, TimeSpan now)
    {
        var memory = (float) morale.AllyDeathMemory.TotalSeconds;
        if (memory <= 0f)
            return 0f;

        var left = 1f - (float) (now - morale.DeathPenaltyAt).TotalSeconds / memory;
        return morale.DeathPenalty * Math.Clamp(left, 0f, 1f);
    }

    /// <summary>The largest steady bonus of a living leader of the mob's group in range.</summary>
    private float GetSteady(EntityUid uid)
    {
        if (!_groups.TryGetKey(uid, out var key) || !_leaders.TryGetValue(key, out var leaders))
            return 0f;

        var steady = 0f;
        var own = _transform.GetMapCoordinates(uid);
        foreach (var other in leaders)
        {
            if (other == uid
                || !TryComp<MobLeaderComponent>(other, out var leader)
                || leader.Steady <= steady
                || !_mobState.IsAlive(other))
                continue;

            var at = _transform.GetMapCoordinates(other);
            if (at.MapId != own.MapId || (at.Position - own.Position).Length() > leader.Range)
                continue;

            steady = leader.Steady;
        }

        return steady;
    }

    /// <summary>The mob's current suppression, from 0 to 1.</summary>
    public float GetSuppression(EntityUid uid)
    {
        return TryComp<MobMoraleComponent>(uid, out var morale) ? GetSuppression(morale, _timing.CurTime) : 0f;
    }

    /// <summary>The mob's morale state as last assessed. Changes nothing, so preconditions may call it.</summary>
    public MobMoraleState GetState(EntityUid uid)
    {
        return TryComp<MobMoraleComponent>(uid, out var morale) ? morale.State : MobMoraleState.Steady;
    }

    /// <summary>
    /// The morale state the mob's tree acts on, after the modes that outrank it: an attack command overrides regroup and
    /// flee, a wary flight's included, and a squad falling back owns the retreat, so regroup leaves it to the squad role.
    /// Surrender always holds. Changes nothing.
    /// </summary>
    public MobMoraleState GetActingState(EntityUid uid)
    {
        var state = GetState(uid);
        if (state is not (MobMoraleState.Regroup or MobMoraleState.Flee))
            return state;

        if (_commands.Kind(uid) == MobCommandKind.Attack)
            return MobMoraleState.Steady;

        if (state == MobMoraleState.Regroup && _squad.TryGetGroup(uid, out var group) && group.Retreating)
            return MobMoraleState.Steady;

        return state;
    }

    /// <summary>Recomputes the mob's morale and returns its state, held for at least its minimum time.</summary>
    public MobMoraleState Reassess(EntityUid uid)
    {
        return TryComp<MobMoraleComponent>(uid, out var morale) ? Reassess(uid, morale) : MobMoraleState.Steady;
    }

    private MobMoraleState Reassess(EntityUid uid, MobMoraleComponent morale)
    {
        var previous = morale.State;
        var state = Evaluate(uid, morale);
        // A mob that can't get away, or that came back, fights on.
        if (state is MobMoraleState.Regroup or MobMoraleState.Flee && _pullBack.MustStay(uid))
            return MobMoraleState.Steady;

        if (state >= MobMoraleState.Flee && _senses.TryGetThreatPosition(uid, out var threat))
            morale.FleeFrom = _ai.Anchor(threat);

        // A move into or out of falling back is planned on at once, as a sensed hostile is. A flicker between steady
        // and cover waits for the next plan, or the running fight plan restarts every time.
        if (state != previous && (state >= MobMoraleState.Regroup || previous >= MobMoraleState.Regroup)
            && HasComp<MobSensesComponent>(uid))
            _senses.Rethink(uid);

        return state;
    }

    /// <summary>Where a fleeing mob last knew its danger to be.</summary>
    public bool TryGetFleeFrom(EntityUid uid, out MapCoordinates position)
    {
        position = MapCoordinates.Nullspace;
        if (!TryComp<MobMoraleComponent>(uid, out var morale) || morale.State < MobMoraleState.Flee)
            return false;

        position = _ai.ToMap(morale.FleeFrom);
        return position.MapId != MapId.Nullspace;
    }

    /// <summary>
    /// Whether a fleeing mob is far enough from its danger, with no hostile in sight, to stop running.
    /// </summary>
    public bool IsSafe(EntityUid uid)
    {
        if (!TryComp<MobMoraleComponent>(uid, out var morale)
            || !TryGetFleeFrom(uid, out var from)
            || _senses.Sense(uid) is { HostileVisible: true })
            return false;

        var own = _transform.GetMapCoordinates(uid);
        return own.MapId == from.MapId && (own.Position - from.Position).Length() >= morale.SafeDistance;
    }

    private MobMoraleState Evaluate(EntityUid uid, MobMoraleComponent morale)
    {
        if (morale.LastStand)
            return MobMoraleState.Steady;

        if (morale.State == MobMoraleState.Surrender)
        {
            var sensed = _senses.Sense(uid);
            if (sensed is { HostileVisible: true })
                _bark.TryBark(uid, MobBarkKind.Surrendered);

            // Danger gone for a while, it gets up: nothing would take it back to a fight it gave up.
            var at = _timing.CurTime;
            if (sensed == null || sensed.HostileVisible || sensed.Hostile != null || at < sensed.ThreatUntil
                || morale.SurrenderDanger < morale.StateSince)
                morale.SurrenderDanger = at;

            if (at - morale.SurrenderDanger < morale.SurrenderRelease)
                return MobMoraleState.Surrender;

            _ai.Log(uid, MobDecisionKind.Morale, null, (float) MobMoraleState.Steady);
            morale.State = MobMoraleState.Steady;
            morale.StateSince = at;
            SetSignal(uid, MobMoraleState.Steady);
            return MobMoraleState.Steady;
        }

        var now = _timing.CurTime;
        var suppression = GetSuppression(morale, now);
        var senses = _senses.Sense(uid);
        var allies = senses?.Allies ?? 0;
        var outnumbered = Math.Clamp((senses?.Hostiles ?? 0) - allies - 1, 0, morale.MaxOutnumbered);
        var damage = _ai.Hurt(uid);

        if (now >= morale.NextLeaderCheck)
        {
            morale.NextLeaderCheck = now + LeaderInterval;
            morale.Steadied = GetSteady(uid);
        }

        morale.Morale = morale.Base
            + morale.Steadied
            + morale.AllyBonus * Math.Min(allies, morale.MaxAllies)
            - morale.OutnumberedPenalty * outnumbered
            - morale.DamagePenalty * damage
            - morale.SuppressionPenalty * suppression
            - GetDeathPenalty(morale, now)
            + morale.SquadWeight * (2f * _squad.GetConfidence(uid) - 1f);

        var previous = morale.State;
        var rallied = false;
        if (previous == MobMoraleState.Flee && now - morale.StateSince > morale.FleeMax)
        {
            morale.RallyUntil = now + morale.RallyTime;
            rallied = true;
        }

        var desired = MobMoraleState.Steady;
        var fleeing = previous == MobMoraleState.Flee;
        // A mob gives up only to a hostile it sees, and breaks only with a danger to run from.
        var seesHostile = senses is { HostileVisible: true };
        var threatened = fleeing || senses != null && (senses.Hostile != null || now < senses.ThreatUntil);
        // Fear alone doesn't break it: it must be hurt before it runs on its own morale and near crit to give up, and a
        // squad holds together until more than its break share is down.
        var mayBreak = _squad.MayBreak(uid);
        if (morale.CanSurrender
            && seesHostile
            && mayBreak
            && damage >= morale.SurrenderHurt
            && (morale.Morale < morale.SurrenderBelow
                || _squad.IsSurrendered(uid)
                || fleeing && now - morale.StateSince >= morale.MinHold && IsCaught(morale, senses)))
            desired = MobMoraleState.Surrender;
        else if (now >= morale.RallyUntil
            && (threatened && morale.FleeBelow > 0f && damage >= morale.FleeHurt && mayBreak
                && morale.Morale < morale.FleeBelow + (fleeing ? morale.RecoverMargin : 0f)
                || _squad.IsRouting(uid)
                || _hive.WantsWithdraw(uid)
                || _wary.IsFleeing(uid)))
            desired = MobMoraleState.Flee;
        else if (allies > 0 && threatened
            && morale.RegroupBelow > 0f
            && morale.Morale < morale.RegroupBelow + (previous == MobMoraleState.Regroup ? morale.RecoverMargin : 0f))
            desired = MobMoraleState.Regroup;
        else if (morale.CoverAbove > 0f
            && suppression > (previous == MobMoraleState.Cover ? morale.CoverExit : morale.CoverAbove))
            desired = MobMoraleState.Cover;

        // A squad that routs breaks one mob after another, not all in the same tick.
        if (desired == MobMoraleState.Flee
            && previous != MobMoraleState.Flee
            && morale.BreakStagger > 0f
            && morale.Morale >= morale.FleeBelow
            && _squad.IsRouting(uid))
        {
            if (morale.BreakAt == TimeSpan.Zero)
                morale.BreakAt = now + TimeSpan.FromSeconds(_random.NextFloat(0f, morale.BreakStagger));

            if (now < morale.BreakAt)
                return previous;
        }

        morale.BreakAt = TimeSpan.Zero;
        if (desired == previous || desired < previous && !rallied && now - morale.StateSince < morale.MinHold)
            return previous;

        if (desired == MobMoraleState.Surrender)
        {
            // Hits taken while it ran don't count towards the last stand of a mob that has given up since.
            morale.FleeHits = 0;
            Surrender(uid, morale);
        }
        else if (desired == MobMoraleState.Flee)
            _bark.TryBark(uid, MobBarkKind.Flee);
        else if (desired == MobMoraleState.Regroup)
        {
            _bark.TryBark(uid, MobBarkKind.FallBack);
            _squad.RequestSupport(uid);
        }

        _ai.Log(uid, MobDecisionKind.Morale, null, (float) desired);
        morale.State = desired;
        morale.StateSince = now;
        SetSignal(uid, desired);
        return desired;
    }

    /// <summary>Whether a hostile the fleeing mob can see is close enough that running is no use.</summary>
    private static bool IsCaught(MobMoraleComponent morale, MobSensesComponent? senses)
    {
        return senses is { HostileVisible: true } && senses.HostileDistance <= morale.SurrenderDistance;
    }

    /// <summary>Puts the mob's weapons away, throwing what won't fit, and raises its hands.</summary>
    private void Surrender(EntityUid uid, MobMoraleComponent morale)
    {
        var own = _transform.GetMapCoordinates(uid);
        var away = Vector2.UnitX;
        if (_senses.TryGetThreatPosition(uid, out var threat) && threat.MapId == own.MapId)
        {
            var offset = own.Position - threat.Position;
            if (offset.LengthSquared() > 0.01f)
                away = new Angle(MathF.PI / 2f).RotateVec(Vector2.Normalize(offset));
        }

        _inventory.PutAwayHeld(uid, away, morale.ThrowDistance);
        _chat.TryEmoteWithChat(uid, SurrenderEmote, ChatTransmitRange.Normal, hideLog: true, ignoreActionBlocker: true);
        _bark.TryBark(uid, MobBarkKind.Surrender);
    }

    /// <summary>Shows the flee or surrender icon over the mob, or clears it.</summary>
    private void SetSignal(EntityUid uid, MobMoraleState state)
    {
        if (state < MobMoraleState.Flee)
        {
            RemComp<MobMoraleSignalComponent>(uid);
            return;
        }

        var signal = EnsureComp<MobMoraleSignalComponent>(uid);
        var wanted = state == MobMoraleState.Surrender ? MobMoraleSignal.Surrender : MobMoraleSignal.Flee;
        if (signal.Signal == wanted)
            return;

        signal.Signal = wanted;
        Dirty(uid, signal);
    }
}
