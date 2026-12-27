using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.NPC;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>
/// Keeps a mob that can't get away in the fight, and brings back one that pulled back once it can fight again.
/// The squad retreat and the morale states ask <see cref="MustStay"/> before they move a mob away.
/// </summary>
public sealed partial class MobPullBackSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private MobCombatSystem _combat = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<MobSensesComponent>> _near = new();

    /// <summary>Whether the mob fights on for now instead of retreating, regrouping or fleeing.</summary>
    public bool MustStay(EntityUid uid)
    {
        if (!TryComp<MobPullBackComponent>(uid, out var pull))
            return false;

        var now = _timing.CurTime;
        if (now < pull.StayUntil)
            return true;

        if (!InContact(uid, pull))
            return false;

        Stay((uid, pull), MobPullBackReason.Contact, pull.StandTime, now);
        return true;
    }

    /// <summary>Makes the mob fight on for its stand time, for the reason given.</summary>
    public void Stand(EntityUid uid, MobPullBackReason reason)
    {
        if (TryComp<MobPullBackComponent>(uid, out var pull) && _timing.CurTime >= pull.StayUntil)
            Stay((uid, pull), reason, pull.StandTime, _timing.CurTime);
    }

    /// <summary>Counts a hit on a mob that is pulling back. Enough of them make it turn and fight.</summary>
    public void NoteHit(EntityUid uid)
    {
        if (!TryComp<MobPullBackComponent>(uid, out var pull) || !pull.Pulling)
            return;

        var now = _timing.CurTime;
        _ai.TallyMelee(uid, MobMeleeStat.PullHits);
        if (pull.Hits == 0 || (now - pull.HitsAt).TotalSeconds > pull.HurtWindow)
        {
            pull.Hits = 0;
            pull.HitsAt = now;
        }

        if (++pull.Hits >= pull.HurtHits)
            Stay((uid, pull), MobPullBackReason.Hurt, pull.StandTime, now);
    }

    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ActiveNPCComponent, MobPullBackComponent, MobSensesComponent,
            TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var pull, out var senses, out var xform))
        {
            if (now < pull.NextCheck)
                continue;

            pull.NextCheck = now + TimeSpan.FromSeconds(_ai.Pace(uid, pull.CheckInterval));
            var pulling = now >= pull.StayUntil && IsPulling(uid);
            if (!pulling)
            {
                pull.Pulling = false;
                continue;
            }

            var distance = ThreatDistance(uid, senses, xform);
            if (!pull.Pulling)
            {
                pull.Pulling = true;
                pull.PullStart = now;
                pull.StartDistance = distance;
                pull.StartAllies = senses.Allies;
                pull.Hits = 0;
                _ai.TallyMelee(uid, MobMeleeStat.PullBacks);
                continue;
            }

            var away = (now - pull.PullStart).TotalSeconds;
            if (senses.Hostiles == 0 && now >= senses.ThreatUntil)
                Stay((uid, pull), MobPullBackReason.Clear, pull.ReturnHold, now);
            else if (away >= pull.GainTime && distance - pull.StartDistance < pull.MinGain)
                Stay((uid, pull), MobPullBackReason.NoGain, pull.StandTime, now);
            else if (senses.Allies - pull.StartAllies >= pull.Reinforced)
                Stay((uid, pull), MobPullBackReason.Reinforced, pull.ReturnHold, now);
            else if (1f - _ai.Hurt(uid) >= pull.HelpHealth && AllyFighting(uid, pull, xform))
                Stay((uid, pull), MobPullBackReason.Help, pull.ReturnHold, now);
            else if (away >= pull.MinAway && 1f - _ai.Hurt(uid) >= pull.RecoverHealth && !_combat.HasEmptyGun(uid))
                Stay((uid, pull), MobPullBackReason.Recovered, pull.ReturnHold, now);
        }
    }

    /// <summary>Whether the mob is moving away from a fight: a squad fall back, or a morale regroup or flee.</summary>
    private bool IsPulling(EntityUid uid)
    {
        return TryComp<MobSquadComponent>(uid, out var squad) && squad.Role == MobSquadRole.FallBack
            || TryComp<MobMoraleComponent>(uid, out var morale)
            && morale.State is MobMoraleState.Regroup or MobMoraleState.Flee;
    }

    /// <summary>Whether a hostile the mob sees is in contact range and fast enough to keep up with it.</summary>
    private bool InContact(EntityUid uid, MobPullBackComponent pull)
    {
        if (!TryComp<MobSensesComponent>(uid, out var senses)
            || senses.Hostile is not { } hostile
            || !senses.HostileVisible
            || senses.HostileDistance > pull.ContactRange)
            return false;

        var own = CompOrNull<MovementSpeedModifierComponent>(uid)?.CurrentSprintSpeed ?? 0f;
        var theirs = CompOrNull<MovementSpeedModifierComponent>(hostile)?.CurrentSprintSpeed ?? 0f;
        return theirs >= own * pull.OutrunFactor;
    }

    private float ThreatDistance(EntityUid uid, MobSensesComponent senses, TransformComponent xform)
    {
        if (senses.Hostile != null)
            return senses.HostileDistance;

        var threat = _ai.ToMap(senses.ThreatPosition);
        return threat.MapId == xform.MapID
            ? (threat.Position - _transform.GetWorldPosition(xform)).Length()
            : 0f;
    }

    /// <summary>
    /// Whether a living ally near the mob has a hostile in contact range and is not pulling back itself.
    /// </summary>
    private bool AllyFighting(EntityUid uid, MobPullBackComponent pull, TransformComponent xform)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(uid, xform), pull.HelpRange, _near);
        foreach (var ally in _near)
        {
            if (ally.Owner != uid
                && ally.Comp.Hostile != null
                && ally.Comp.HostileDistance <= pull.ContactRange
                && _mobState.IsAlive(ally)
                && _faction.IsEntityFriendly(uid, ally.Owner)
                && !IsPulling(ally))
                return true;
        }

        return false;
    }

    private void Stay(Entity<MobPullBackComponent> ent, MobPullBackReason reason, float seconds, TimeSpan now)
    {
        var returned = reason >= MobPullBackReason.Clear;
        ent.Comp.StayUntil = now + TimeSpan.FromSeconds(seconds);
        ent.Comp.Pulling = false;
        ent.Comp.Hits = 0;
        _ai.TallyMelee(ent, returned ? MobMeleeStat.PullReturns : MobMeleeStat.PullStays);
        _ai.Log(ent, returned ? MobDecisionKind.PullBackReturn : MobDecisionKind.PullBackStay, null, (float) reason);
        if (TryComp<MobSensesComponent>(ent, out var senses))
            senses.Rethink = true;
    }
}
