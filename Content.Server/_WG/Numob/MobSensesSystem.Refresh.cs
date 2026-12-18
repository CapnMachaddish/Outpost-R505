using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash.Components;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC.HTN;
using Content.Shared.NPC.Components;
using Content.Shared._WG.Performance;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server._WG.Numob;

/// <summary>The sense pass: what each mob knows, sees and picks as its hostile.</summary>
public sealed partial class MobSensesSystem
{
    [Dependency] private MobCommandSystem _commands = default!;
    [Dependency] private MobFamilySystem _family = default!;
    [Dependency] private MobSearchSystem _search = default!;
    [Dependency] private MobSquadSystem _squad = default!;

    /// <summary>Most known hostiles one pass checks the line of fire to, best scored first.</summary>
    private const int FireLineChecks = 3;

    /// <summary>Most wall rays those checks cast in one pass; past it an ally counts as in the line.</summary>
    private const int FireLineRays = 12;

    private readonly HashSet<Entity<NpcFactionMemberComponent>> _kin = new();
    private readonly Dictionary<EntityUid, MobVerdict> _verdicts = new();

    /// <summary>Adds the mobs in sight range whose family the mob's own is hostile to (<see cref="MobFamilyPrototype.HostileTo"/>).</summary>
    private void AddFamilyHostiles(EntityUid uid, MapCoordinates own, float vision,
        IReadOnlyDictionary<string, MobFamilyRelation> relations)
    {
        // Every mob with a family is a faction member, so the faction index finds them without walking inventories.
        _kin.ClearAndTrim();
        _faction.WgGetNearbyMembers(uid, vision, _kin);
        foreach (var other in _kin)
        {
            if (other.Owner != uid
                && TryComp<NumobComponent>(other.Owner, out var numob)
                && numob.ActiveFamily is { } family
                && relations.GetValueOrDefault(family.Id) == MobFamilyRelation.Hostile
                && !_hostiles.Contains(other.Owner))
                _hostiles.Add(other.Owner);
        }
    }

    /// <summary>
    /// Drops or holds this pass's candidates and the mob's known hostiles by its family's relations and, for a mob with
    /// <see cref="MobRulesComponent"/>, the rules modules give through <see cref="MobJudgeHostileEvent"/>. Each hostile
    /// is judged once a pass; a commanded attack target is fought whatever they say.
    /// </summary>
    private void Judge(EntityUid uid, MobSensesComponent senses, IReadOnlyDictionary<string, MobFamilyRelation>? relations,
        TimeSpan now)
    {
        var rules = HasComp<MobRulesComponent>(uid);
        if (relations == null && !rules && !HasComp<MobWaryComponent>(uid))
            return;

        _verdicts.Clear();
        var attack = _commands.AttackTarget(uid);
        for (var i = _hostiles.Count - 1; i >= 0; i--)
        {
            var target = _hostiles[i];
            switch (Verdict(uid, senses, target, attack, relations, rules, now))
            {
                case MobVerdict.Ignore:
                    _hostiles.RemoveAt(i);
                    break;
                case MobVerdict.Hold:
                    _held.Add(target);
                    break;
            }
        }

        var known = senses.Known;
        for (var i = known.Count - 1; i >= 0; i--)
        {
            var target = known[i].Uid;
            switch (Verdict(uid, senses, target, attack, relations, rules, now))
            {
                case MobVerdict.Ignore:
                    known.RemoveAt(i);
                    break;
                case MobVerdict.Hold:
                    _held.Add(target);
                    break;
            }
        }
    }

    /// <summary>Whether no other known hostile stands within the range of this one.</summary>
    private bool IsAlone(MobKnownHostile entry, MapCoordinates position, List<MobKnownHostile> known, float range)
    {
        foreach (var other in known)
        {
            if (other == entry)
                continue;

            var near = KnownAt(other);
            if (near.MapId == position.MapId && (near.Position - position.Position).Length() <= range)
                return false;
        }

        return true;
    }

    /// <summary>The known hostile's map position, as worked out once by the running pass.</summary>
    private MapCoordinates KnownAt(MobKnownHostile entry)
    {
        return _knownAt.TryGetValue(entry, out var at) ? at : _ai.ToMap(entry.Position);
    }

    /// <summary>One hostile's verdict this pass: the family's relation first, then the modules' rules.</summary>
    private MobVerdict Verdict(EntityUid uid, MobSensesComponent senses, EntityUid target, EntityUid? attack,
        IReadOnlyDictionary<string, MobFamilyRelation>? relations, bool rules, TimeSpan now)
    {
        if (target == attack)
            return MobVerdict.Engage;

        if (_verdicts.TryGetValue(target, out var verdict))
            return verdict;

        verdict = MobVerdict.Engage;
        switch (relations == null ? MobFamilyRelation.None : _family.Relation(relations, target))
        {
            case MobFamilyRelation.Allied:
                verdict = MobVerdict.Ignore;
                break;
            // A spared family is left be until it hurts the mob.
            case MobFamilyRelation.Spared:
                var struck = senses.Threat == target && now < senses.ThreatUntil
                    || Find(senses.Known, target) is { Damage: > 0f };
                if (!struck)
                    verdict = MobVerdict.Ignore;
                break;
        }

        if (verdict == MobVerdict.Engage && TryComp<MobWaryComponent>(uid, out var wary)
            && _wary.HoldsOff(wary, target))
            verdict = MobVerdict.Hold;

        if (rules && verdict != MobVerdict.Ignore)
        {
            var ev = new MobJudgeHostileEvent(uid, target);
            ev.Rule(verdict);
            RaiseLocalEvent(ref ev);
            verdict = ev.Verdict;
        }

        _verdicts[target] = verdict;
        return verdict;
    }

    /// <summary>
    /// Makes a hostile known at a point someone else saw it, as placed there at <paramref name="seenAt"/>. The mob's
    /// own sighting this pass, or a newer placing, wins; a point the mob can see empty is dropped as any other.
    /// <paramref name="held"/> sets whether it is held; null leaves a known one as it was.
    /// </summary>
    public void Recall(Entity<MobSensesComponent> ent, EntityUid hostile, EntityCoordinates at, TimeSpan seenAt, TimeSpan now,
        bool? held = null)
    {
        RecallEntry(ent, hostile, at, seenAt, now, held);
    }

    /// <summary><see cref="Recall"/>, giving the known entry afterwards, or null when the report was dropped.</summary>
    private MobKnownHostile? RecallEntry(Entity<MobSensesComponent> ent, EntityUid hostile, EntityCoordinates at,
        TimeSpan seenAt, TimeSpan now, bool? held)
    {
        var entry = Find(ent.Comp.Known, hostile);
        if (entry == null && ent.Comp.SeenEmpty.TryGetValue(hostile, out var empty))
        {
            // A report no newer than the look that found the spot empty tells it nothing.
            if (seenAt <= empty)
                return null;
            ent.Comp.SeenEmpty.Remove(hostile);
        }

        if (entry == null)
        {
            entry = new MobKnownHostile { Uid = hostile, Weapon = GetWeapon(hostile), NoticedAt = now, Held = held ?? false };
            ent.Comp.Known.Add(entry);
            RaiseContact(ent.Owner, hostile, _ai.ToMap(at));
        }
        else
        {
            if (held is { } hold)
                entry.Held = hold;
            if (entry.Visible || entry.PositionAt >= seenAt)
                return entry;
        }

        entry.Position = at;
        entry.PositionAt = seenAt;
        if (entry.KnownUntil < now + ent.Comp.ThreatMemory)
            entry.KnownUntil = now + ent.Comp.ThreatMemory;
        return entry;
    }

    /// <summary>
    /// Holds the unseen hostiles enough of the mob's squad already go after (<see cref="MobSquadComponent.Hunters"/>),
    /// so the rest watch for them instead of all setting out. A hostile that hurt the mob, or its own target, is never held.
    /// </summary>
    private void HoldHunted(EntityUid uid, List<MobKnownHostile> known, EntityUid? own)
    {
        if (known.Count == 0
            || !TryComp<MobSquadComponent>(uid, out var squad)
            || squad.Hunters <= 0)
            return;

        // The squad, not the whole group: every planet mob of one faction is one group. A mob not yet put in a squad
        // (squads form on the squad update) counts its group meanwhile.
        IReadOnlyList<EntityUid> members;
        if (_squad.TryGetGroup(uid, out var group))
            members = group.Members;
        else if (_groups.TryGetKey(uid, out var key))
            members = _groups.Members(key);
        else
            return;

        _hunters.Clear();
        foreach (var member in members)
        {
            if (member != uid && CompOrNull<MobSensesComponent>(member)?.Hostile is { } hunted && _mobState.IsAlive(member))
                _hunters[hunted] = _hunters.GetValueOrDefault(hunted) + 1;
        }

        foreach (var entry in known)
        {
            if (entry.Held || entry.Visible || entry.Damage > 0f || entry.Uid == own)
                continue;

            entry.Held = _hunters.GetValueOrDefault(entry.Uid) >= squad.Hunters;
        }
    }

    /// <summary>
    /// The one way a module outside numob tells a mob of a hostile, as a radio report, a shared alert or a grudge does.
    /// The hostile is known at <paramref name="at"/> (where it stands now when null) as placed at
    /// <paramref name="seenAt"/> (now when null), and kept in memory at least until <paramref name="keepUntil"/>.
    /// <paramref name="alert"/> also gives the mob a contact alert there. The next sense pass filters it as any other.
    /// </summary>
    public void Report(EntityUid mob, EntityUid hostile, EntityCoordinates? at = null, TimeSpan? seenAt = null,
        TimeSpan? keepUntil = null, bool? held = null, bool alert = false)
    {
        if (!TryComp<MobSensesComponent>(mob, out var senses) || TerminatingOrDeleted(hostile))
            return;

        var now = _timing.CurTime;
        var entry = Find(senses.Known, hostile);
        // With no place given, one it already knows stays where it was last placed, so a report is no wallhack.
        if (at != null || entry == null)
            entry = RecallEntry((mob, senses), hostile, at ?? Transform(hostile).Coordinates, seenAt ?? now, now, held);
        else if (held is { } hold)
            entry.Held = hold;

        if (entry == null)
            return;

        if (keepUntil is { } until && entry.KnownUntil < until)
            entry.KnownUntil = until;

        if (alert)
            SetAlert(mob, senses, _transform.ToMapCoordinates(entry.Position), now, MobAlertKind.Contact);
    }

    /// <summary>
    /// Senses now: updates the mob's known hostiles, its hostile and allies, barks, alerts allies and schedules the
    /// next pass at its sense interval, or its contact interval while it has a hostile, an alert or is braced.
    /// </summary>
    public void Refresh(EntityUid uid, MobSensesComponent senses)
    {
        var outer = _sensing;
        _sensing = uid;
        try
        {
            RunPass(uid, senses);
            UpdateAlertLevel(uid, senses, _timing.CurTime);
        }
        finally
        {
            _sensing = outer;
        }
    }

    /// <summary>
    /// Whether the mob's fight is between NPCs with no player close enough to watch.
    /// </summary>
    private bool Unwatched(MobSensesComponent senses, MapCoordinates own, TimeSpan now)
    {
        return senses.UnwatchedContactScale > 1f
            && own.MapId != MapId.Nullspace
            && !HasComp<ActorComponent>(senses.Hostile)
            && !(now < senses.ThreatUntil && HasComp<ActorComponent>(senses.Threat))
            && _ai.IsFarFromPlayers(own, senses.UnwatchedRange);
    }

    private void RunPass(EntityUid uid, MobSensesComponent senses)
    {
        var now = _timing.CurTime;
        var own = _transform.GetMapCoordinates(uid);
        // A mob far from every player senses less often while nothing troubles it; one in contact never does.
        senses.Far = !InContact(senses, now)
            && own.MapId != MapId.Nullspace
            && TryComp<NumobComponent>(uid, out var ai)
            && _ai.IsFarFromPlayers(ai, own);
        var interval = senses.Hostile != null || now < senses.AlertUntil || now < senses.BracedUntil
            ? senses.ContactSenseInterval * (Unwatched(senses, own, now) ? MathF.Max(1f, senses.UnwatchedContactScale) : 1f)
            : senses.SenseInterval * (senses.Far ? MathF.Max(1f, senses.FarIntervalScale) : 1f);
        interval = _ai.Pace(uid, interval);

        senses.NextSense = now + interval * _random.NextFloat(0.9f, 1.1f);
        senses.Passes++;
        _passSight.Clear();
        // A mob in nullspace, such as one inside a container being moved, has no parent to look from.
        if (own.MapId == MapId.Nullspace)
            return;

        _firstSeen.Clear();
        if (senses.Resting && senses.RestWakeAt != TimeSpan.Zero && now >= senses.RestWakeAt)
        {
            senses.Resting = false;
            SetAlert(uid, senses, senses.RestWakeOrigin, now, MobAlertKind.Loud, true);
        }

        var vision = senses.Resting ? 0f : Vision(uid);
        if (now >= senses.NextFind && !senses.Resting)
            Find((uid, senses), own, vision, now);
        var previous = senses.Hostile;
        var threat = now < senses.ThreatUntil ? senses.Threat : null;
        var known = senses.Known;

        var inverse = _transform.GetInvWorldMatrix(Transform(uid).ParentUid);
        var facing = _transform.GetWorldRotation(uid).ToWorldVec();
        var step = senses.LastSense == TimeSpan.Zero ? FirstStep : MathF.Min(1f, (float) (now - senses.LastSense).TotalSeconds);
        _noticed.Clear();
        var ownLocal = Vector2.Transform(own.Position, inverse);

        foreach (var entry in known)
        {
            entry.Visible = false;
            entry.Near = false;
        }

        // A flashed or blinded mob sees nothing: what it knew goes hidden, and it falls back on where that was.
        var blinded = senses.Blindable && (HasComp<FlashedComponent>(uid) || HasComp<TemporaryBlindnessComponent>(uid));
        if (blinded && !senses.Blinded)
        {
            _bark.TryBark(uid, MobBarkKind.Hit);
            _ai.Log(uid, MobDecisionKind.Blinded, own);
        }

        senses.Blinded = blinded;

        _hostiles.Clear();
        _held.Clear();
        _faction.GetNearbyHostiles(uid, vision, _hostiles);
        var relations = _family.Relations(uid);
        if (relations != null && relations.Values.Contains(MobFamilyRelation.Hostile))
            AddFamilyHostiles(uid, own, vision, relations);

        var candidates = new MobSenseHostilesEvent(_hostiles, known, _held);
        RaiseLocalEvent(uid, ref candidates);
        // Before judging, so the rules' own sight tests hit the cache.
        ComputeSight(uid, senses, own, vision, previous, now);
        if (candidates.HoldUnseenRange > 0f)
            HoldUnseen(known, candidates.HoldUnseenRange);

        Judge(uid, senses, relations, now);
        foreach (var entry in known)
        {
            entry.Held = _held.Contains(entry.Uid);
        }

        foreach (var hostile in _hostiles)
        {
            if (!_passSight.TryGetValue(hostile, out var sight))
                continue;

            var position = sight.Position;
            var distance = sight.Distance;
            var visible = sight.Visible;
            var entry = Find(known, hostile);
            if (entry == null)
            {
                if (!visible || !Notice(uid, senses, hostile, own, position, distance, vision, facing, step, now))
                    continue;

                entry = new MobKnownHostile { Uid = hostile, NoticedAt = now, Held = _held.Contains(hostile) };
                known.Add(entry);
                RaiseContact(uid, hostile, position);
            }

            entry.Near = true;
            // Intuition runs from the mob's own last sense of it: a place it was told of stays where it was placed.
            var intuited = entry.SensedAt > TimeSpan.Zero && now - entry.SensedAt <= senses.Intuition;
            var anchored = visible || intuited ? _ai.Anchor(hostile, position) : entry.Position;
            entry.Position = anchored;

            if (!visible)
                continue;

            entry.Visible = true;
            entry.PositionAt = now;
            entry.Weapon = GetWeapon(hostile);
            if (entry.LastSeen == TimeSpan.Zero)
                _firstSeen.Add(hostile);

            entry.LastSeen = now;
            entry.SensedAt = now;
            entry.SeenPosition = anchored;
            entry.Velocity = TryComp<PhysicsComponent>(hostile, out var moving)
                ? _ai.AnchorDirection(anchored, moving.LinearVelocity)
                : Vector2.Zero;
            entry.KnownUntil = now + senses.HostileMemory;

            var local = Vector2.Transform(position.Position, inverse);
            var toSelf = ownLocal - local;
            var sampled = (float) (now - entry.RushSampleAt).TotalSeconds;
            var fresh = sampled > 0f && sampled <= senses.SenseInterval.TotalSeconds * SampleGap;
            var apart = toSelf.Length() > 0.01f;
            // Speed towards the mob since the last sample; each check below gates it on a non-zero distance.
            var closing = fresh ? Vector2.Dot(local - entry.RushSample, Vector2.Normalize(toSelf)) / sampled : 0f;
            if (fresh && distance <= senses.RushRange && apart && closing >= senses.RushSpeed)
            {
                if (now >= senses.RushedUntil)
                    _bark.TryBark(uid, MobBarkKind.Rushed, target: hostile);

                senses.RushedUntil = now + senses.RushHold;
            }

            if (hostile == previous && now >= senses.FledUntil && fresh && distance >= senses.FledRange
                && toSelf.LengthSquared() > 0.0001f
                && closing <= -senses.FledSpeed)
            {
                senses.FledUntil = now + senses.FledHold;
                _bark.TryBark(uid, MobBarkKind.TargetFled, target: hostile);
            }

            if (hostile == previous && senses.LeaveSpeed > 0f && fresh && distance >= senses.FledRange && apart
                && closing <= -senses.LeaveSpeed)
                senses.LeavingUntil = now + senses.LeaveHold;

            entry.RushSample = local;
            entry.RushSampleAt = now;
        }

        var sensed = new MobSensedHostilesEvent(known, now);
        RaiseLocalEvent(uid, ref sensed);

        Forget(senses, step);
        var first = senses.LastSense == TimeSpan.Zero;
        var elapsed = (float) (now - senses.LastSense).TotalSeconds;
        senses.LastSense = now;
        var staleCheck = senses.Passes % StaleCheckEvery == 0;
        MapCoordinates? lost = null;
        // Every entry's place is worked out once per pass, not once per loop that reads it.
        _knownAt.Clear();
        for (var i = known.Count - 1; i >= 0; i--)
        {
            var entry = known[i];
            var position = _ai.ToMap(entry.Position);
            _knownAt[entry] = position;
            entry.Distance = position.MapId == own.MapId ? (position.Position - own.Position).Length() : float.MaxValue;
            var alive = IsFighting(entry.Uid, senses.SparesSurrendered) && !_mercy.Spares(uid, entry.Uid);
            var gone = entry.Uid != threat
                && (now >= entry.KnownUntil
                    || position.MapId != own.MapId
                    || (staleCheck || entry.Uid == previous)
                    && !entry.Visible
                    && now - entry.PositionAt > senses.Intuition
                    && entry.Distance <= vision
                    // One past this pass's ray budget may stand there unseen-for-now: it waits for a pass that looks.
                    && !(_passSight.TryGetValue(entry.Uid, out var pass) && !pass.Checked)
                    && CanSee(own, position));

            if (!alive || gone)
            {
                if (alive && entry.Uid == previous && position.MapId == own.MapId)
                {
                    lost = position;
                    var velocity = _ai.ToWorldDirection(entry.SeenPosition, entry.Velocity);
                    senses.LostPosition = entry.Position;
                    senses.LostHeading = velocity.LengthSquared() > 0.25f
                        ? _ai.AnchorDirection(entry.Position, Vector2.Normalize(velocity))
                        : Vector2.Zero;
                    senses.LostAt = now;
                }

                // Seen empty: an ally's report no newer than this look is not taken up again.
                if (alive && gone && now < entry.KnownUntil && position.MapId == own.MapId)
                    LetGo(senses, entry.Uid, now);

                // A plan in progress still aims at it, such as a melee swing, so the mob plans again.
                if (!alive && entry.Uid == previous)
                {
                    senses.Rethink = true;
                    senses.DropPlan = true;
                }

                known.RemoveAt(i);
                continue;
            }

            entry.Damage = MathF.Max(0f, entry.Damage - senses.DamageDecay * elapsed);
        }

        if (lost != null)
        {
            _ai.Log(uid, MobDecisionKind.Lost, lost);
            SetAlert(uid, senses, lost.Value, now, now < senses.LoudUntil ? MobAlertKind.Loud : MobAlertKind.Quiet, true);
        }

        if (previous != null && senses.GuardTime > TimeSpan.Zero)
            senses.GuardUntil = now + senses.GuardTime;

        senses.NearestAlly = null;
        senses.Hostiles = known.Count;
        senses.Guns = 0;
        var calm = known.Count == 0 && threat == null;
        if (calm && !first && now >= senses.AlertUntil)
        {
            ClearHostile(uid, senses, vision, "calm");
            return;
        }

        senses.Allies = 0;
        var nearest = senses.AllyRange * senses.AllyRange;
        _crowd.ClearAndTrim();
        _nearby.ClearAndTrim();
        _faction.WgGetNearbyMembers(uid, senses.AllyRange, _nearby);
        foreach (var ally in _nearby)
        {
            if (ally.Owner == uid || !_mobState.IsAlive(ally) || !IsAllyCached(uid, ally.Owner))
                continue;

            senses.Allies++;
            if (TryComp<MobSensesComponent>(ally, out var allySenses) && allySenses.Hostile is { } theirs)
                _crowd[theirs] = _crowd.GetValueOrDefault(theirs) + 1;

            var distance = (_transform.GetMapCoordinates(ally).Position - own.Position).LengthSquared();
            if (distance > nearest)
                continue;

            nearest = distance;
            senses.NearestAlly = ally;
        }

        if (calm)
        {
            ClearHostile(uid, senses, vision, "none known");
            return;
        }

        // Only known targets can be pursued. Avoid atmosphere and blast checks on unseen candidates.
        if (senses.SafePursuit)
        {
            var ordered = _commands.AttackTarget(uid);
            var tolerance = CompOrNull<MobEvaComponent>(uid)?.FoulAir ?? 1f;
            var needsAir = !_eva.IsImmune(uid) && _eva.InBreathableAir(uid, tolerance);
            foreach (var target in known)
            {
                if (!target.Held && target.Uid != ordered && UnsafeTarget(uid, target.Uid, needsAir, tolerance))
                    target.Held = true;
            }
        }

        HoldHunted(uid, known, previous);
        var hard = TryComp<MobLeashComponent>(uid, out var leash) && leash.Hard;
        MobKnownHostile? best = null;
        var aim = known.Count > 1 && GetWeapon(uid) == MobThreatWeapon.Gun ? CompOrNull<MobAimComponent>(uid) : null;
        var stuck = aim != null
            && aim.BlockedAt != TimeSpan.Zero
            && (now - aim.BlockedAt).TotalSeconds <= aim.FireLineMoveAfter
            && (now - aim.BlockedSince).TotalSeconds >= aim.FireLineMoveAfter;
        foreach (var entry in known)
        {
            entry.Score = float.MinValue;
            var position = KnownAt(entry);
            if (position.MapId != own.MapId)
                continue;

            if (hard && !_ai.IsInsideLeash(uid, Transform(entry.Uid).GridUid, position))
                continue;

            if (entry.Weapon == MobThreatWeapon.Gun)
                senses.Guns++;

            if (entry.Held)
                continue;

            entry.Score = 1f - entry.Distance / MathF.Max(vision, 0.01f)
                + (entry.Visible ? senses.VisibleWeight : 0f)
                + senses.DamageWeight * MathF.Min(1f, entry.Damage / senses.DamageScale)
                - senses.CrowdWeight * _crowd.GetValueOrDefault(entry.Uid)
                + (entry.Uid == previous ? senses.StickWeight : 0f)
                + (entry.Weapon switch
                {
                    MobThreatWeapon.Gun => senses.ArmedWeight,
                    MobThreatWeapon.Melee => senses.ArmedWeight / 2f,
                    _ => 0f,
                });

            if (senses.HurtWeight > 0f)
                entry.Score += senses.HurtWeight * _ai.Hurt(entry.Uid);

            if (senses.IsolatedWeight > 0f && known.Count > 1 && IsAlone(entry, position, known, senses.IsolatedRange))
                entry.Score += senses.IsolatedWeight;
        }

        known.Sort(static (a, b) => b.Score.CompareTo(a.Score));
        if (aim != null)
            ScoreFireLines(uid, senses, aim, known, own, previous, stuck);

        if (known.Count > 0 && known[0].Score > float.MinValue)
            best = known[0];

        if (best == null)
        {
            ClearHostile(uid, senses, vision, "none scored");
            return;
        }

        var bestAt = KnownAt(best);
        if (best.Visible)
        {
            var again = false;
            if (best.Uid != previous || !senses.HostileVisible || senses.LostCalled)
                again = _memory.Seen(uid, best.Uid, bestAt);
            else
                _memory.Touch(uid, best.Uid, bestAt);

            if (previous == null || senses.LostCalled || again)
                _bark.TryBark(uid, MobBarkKind.Contact, target: best.Uid, variant: again ? MobBarkSystem.Again : null);

            if (again)
            {
                senses.CalloutAt = now;
                _ai.Log(uid, MobDecisionKind.KnownAgain, bestAt);
            }
            else if (previous == null)
                senses.CalloutAt = now + TimeSpan.FromSeconds(_random.NextFloat(senses.CalloutDelayMin, senses.CalloutDelayMax));

            senses.LostCalled = false;
        }
        else if (!senses.LostCalled && best.Uid == previous && now - best.LastSeen > senses.LostGap)
        {
            senses.LostCalled = true;
            senses.TenseUntil = now + senses.TenseTime;
            _memory.Lost(uid);
            _bark.TryBark(uid, MobBarkKind.Lost, target: best.Uid);
        }

        UpdateVisibilityRethink(uid, senses, best, previous, now);
        senses.Hostile = best.Uid;
        senses.HostilePosition = best.Position;
        senses.HostileDistance = best.Distance;
        senses.HostileVisible = best.Visible;
        senses.HostileWeapon = best.Weapon;
        if (best.LastSeen > TimeSpan.Zero)
        {
            senses.LastSeen = best.LastSeen;
            senses.LastSeenPosition = best.SeenPosition;
        }

        // The senses keep their hostile under their own key, and retarget the plan's only while it fights.
        if (best.Uid != previous && TryComp<HTNComponent>(uid, out var htn))
        {
            htn.Blackboard.SetValue(NumobBlackboard.Hostile, best.Uid);
            if (htn.Blackboard.ContainsKey(TargetKey) && RetargetsFight(htn))
                htn.Blackboard.SetValue(TargetKey, best.Uid);
        }

        if (best.Visible && now >= senses.CalloutAt)
            AlertAllies((uid, senses), bestAt, null, now, best.Uid);

        if (senses.NoPath != null && (senses.NoPath != best.Uid || now - senses.NoPathAt > senses.NoPathMemory))
            senses.NoPath = null;
    }

    /// <summary>
    /// Asks for a replan when the hostile changes, or when it is first seen at all, at once. A flip of whether the same
    /// hostile is visible must hold for <see cref="MobSensesComponent.VisibilityHold"/> first, so one flickering in a
    /// doorway doesn't replan the mob every pass.
    /// </summary>
    private void UpdateVisibilityRethink(EntityUid uid, MobSensesComponent senses, MobKnownHostile best, EntityUid? previous,
        TimeSpan now)
    {
        if (best.Uid != previous || best.Visible && _firstSeen.Contains(best.Uid))
        {
            // A running combat task takes the new target below. Keep its scheduled replan for like-for-like switches.
            if (previous != null && best.Visible && senses.HostileVisible && best.Weapon == senses.HostileWeapon
                && TryComp<HTNComponent>(uid, out var htn) && htn.PlanningJob == null
                && htn.Blackboard.ContainsKey(TargetKey) && RetargetsFight(htn))
                return;

            Rethink(uid, senses);
            return;
        }

        if (best.Visible == senses.PlannedVisible)
        {
            senses.VisibilityChangedAt = TimeSpan.Zero;
            return;
        }

        if (senses.VisibilityChangedAt == TimeSpan.Zero)
            senses.VisibilityChangedAt = now;

        if (now - senses.VisibilityChangedAt >= senses.VisibilityHold)
            Rethink(uid, senses);
    }

    /// <summary>
    /// Takes a mob gunner's score off the best known hostiles it sees with an ally in its line of fire, checking at
    /// most <see cref="FireLineChecks"/> of them and <see cref="FireLineRays"/> wall rays, then sorts them again. Its
    /// current hostile counts as blocked while its fire has stayed held (<paramref name="stuck"/>).
    /// </summary>
    private void ScoreFireLines(EntityUid uid, MobSensesComponent senses, MobAimComponent aim, List<MobKnownHostile> known,
        MapCoordinates own, EntityUid? previous, bool stuck)
    {
        var checks = 0;
        var changed = false;
        _fireLineRays = FireLineRays;
        try
        {
            foreach (var entry in known)
            {
                if (entry.Score == float.MinValue)
                    continue;

                bool blocked;
                if (entry.Uid == previous)
                    blocked = stuck;
                else if (!entry.Visible || checks >= FireLineChecks)
                    continue;
                else
                {
                    checks++;
                    blocked = AllyInFireLine(uid, own, KnownAt(entry), aim, 0f);
                }

                // Only penalties remain in this descending list. No later candidate can beat a clear one.
                if (!blocked && senses.BlockedWeight >= 0f)
                    break;
                if (!blocked)
                    continue;

                entry.Score -= senses.BlockedWeight;
                changed = true;
            }
        }
        finally
        {
            _fireLineRays = -1;
        }

        if (changed)
            known.Sort(static (a, b) => b.Score.CompareTo(a.Score));
    }

    /// <summary>
    /// Holds every candidate and known hostile the pass didn't see within the range, for a module that asked
    /// (<see cref="MobSenseHostilesEvent.HoldUnseenRange"/>), from the pass's own sight rather than new rays.
    /// </summary>
    private void HoldUnseen(List<MobKnownHostile> known, float range)
    {
        foreach (var hostile in _hostiles)
        {
            if (!(_passSight.TryGetValue(hostile, out var sight) && sight.Visible && sight.Distance <= range))
                _held.Add(hostile);
        }

        foreach (var entry in known)
        {
            if (!(_passSight.TryGetValue(entry.Uid, out var sight) && sight.Visible && sight.Distance <= range))
                _held.Add(entry.Uid);
        }
    }

    /// <summary>
    /// Works out the mob's one <see cref="MobAlertLevel"/> from the states that make it alert. The only place it is
    /// derived; everything else reads <see cref="MobSensesComponent.AlertLevel"/>.
    /// </summary>
    private void UpdateAlertLevel(EntityUid uid, MobSensesComponent senses, TimeSpan now)
    {
        senses.AlertLevel = AlertLevelOf(uid, senses, now);
    }

    private MobAlertLevel AlertLevelOf(EntityUid uid, MobSensesComponent senses, TimeSpan now)
    {
        if (senses.Hostile != null)
            return MobAlertLevel.Engaged;

        var alert = now < senses.AlertUntil;
        if (now < senses.ThreatUntil || alert && senses.AlertKind >= MobAlertKind.Loud)
            return MobAlertLevel.Alerted;

        if (alert || TryComp<MobSearchComponent>(uid, out var search) && _search.TryGetSearch((uid, search), out _))
            return MobAlertLevel.Searching;

        if (now < senses.BracedUntil
            || now < senses.GuardUntil
            || _wary.GetState(uid) is MobWaryState.Uneasy or MobWaryState.Hold)
            return MobAlertLevel.Uneasy;

        foreach (var awareness in senses.Awareness.Values)
        {
            if (awareness >= senses.SuspectAt)
                return MobAlertLevel.Uneasy;
        }

        return MobAlertLevel.Calm;
    }

    /// <summary>
    /// Works out which of this pass's candidates the mob sees, before they are judged: those fighting, on its map and
    /// within vision, its current hostile first and then nearest first, casting at most <see cref="SightRays"/> sight
    /// rays. The rest stay unchecked, neither seen nor dropped as gone this pass.
    /// </summary>
    private void ComputeSight(EntityUid uid, MobSensesComponent senses, MapCoordinates own, float vision, EntityUid? previous,
        TimeSpan now)
    {
        _sightOrder.Clear();
        foreach (var hostile in _hostiles)
        {
            if (_passSight.ContainsKey(hostile) || !IsFighting(hostile, senses.SparesSurrendered)
                || _mercy.Spares(uid, hostile))
                continue;

            var position = _transform.GetMapCoordinates(hostile);
            if (position.MapId != own.MapId)
                continue;

            var squared = (position.Position - own.Position).LengthSquared();
            if (squared > vision * vision)
                continue;

            var distance = MathF.Sqrt(squared);
            _passSight[hostile] = new PassSight(position, distance, false, false);
            _sightOrder.Add((hostile, hostile == previous ? -1f : distance));
        }

        _sightOrder.Sort(static (a, b) => a.Order.CompareTo(b.Order));
        var rays = 0;
        foreach (var (hostile, _) in _sightOrder)
        {
            var sight = _passSight[hostile];
            if (senses.Blinded
                // Within the dark sight range light makes no difference, so it isn't looked up.
                || sight.Distance > senses.DarkSightRange
                && sight.Distance > MathF.Min(vision,
                    SightRange(senses, hostile, vision, now) * (hostile == previous ? senses.TrackFactor : 1f))
                || IsStealthed(hostile, senses.StealthThreshold))
            {
                _passSight[hostile] = sight with { Checked = true };
                continue;
            }

            if (rays >= SightRays)
                break;

            rays++;
            _passSight[hostile] = sight with { Checked = true, Visible = SightRay(uid, hostile, own, sight.Position, now, fresh: true) };
        }
    }
}
