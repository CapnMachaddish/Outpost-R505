using Content.Server.NPC.Systems;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Keeps a lurking mob out of a hostile's sight until something makes it commit to the fight.</summary>
public sealed partial class MobLurkSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(0.5);

    private readonly HashSet<Entity<MobStateComponent>> _nearby = new();
    private readonly HashSet<Entity<MobLurkComponent>> _lurkers = new();
    private readonly List<Entity<MobLurkComponent>> _group = new();

    /// <summary>Each group member's squared distance to the way in, read by <see cref="_byDistance"/>.</summary>
    private readonly Dictionary<EntityUid, float> _distances = new();

    private Comparison<Entity<MobLurkComponent>> _byDistance = default!;

    public override void Initialize()
    {
        base.Initialize();
        _byDistance = (a, b) => _distances[a.Owner].CompareTo(_distances[b.Owner]);

        SubscribeLocalEvent<MobLurkComponent, DamageChangedEvent>(OnDamageChanged);

        // Decides on what the sense pass just saw, before the NPCs plan on it.
        UpdatesAfter.Add(typeof(MobSensesSystem));
        UpdatesBefore.Add(typeof(NPCSystem));
    }

    /// <summary>Re-decides each awake lurker's lurk once per sense interval, so the precondition only reads it.</summary>
    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobLurkComponent, ActiveNPCComponent, NumobComponent>();
        while (query.MoveNext(out var uid, out var lurk, out _, out var ai))
        {
            if (ai.Live && now >= lurk.NextCheck)
                Reassess((uid, lurk), now);
        }
    }

    private void OnDamageChanged(Entity<MobLurkComponent> ent, ref DamageChangedEvent args)
    {
        if (_ai.Running && args.DamageIncreased && _ai.TryAttacker(ent.Owner, args.Origin, out _))
            ent.Comp.HurtUntil = _timing.CurTime + ent.Comp.Patience;
    }

    /// <summary>Whether the mob lurks, as the update last decided. Reading it changes nothing.</summary>
    public bool ShouldLurk(EntityUid uid)
    {
        return TryComp<MobLurkComponent>(uid, out var lurk) && lurk.Lurking;
    }

    /// <summary>Decides now whether the mob keeps lurking, committing it when a limit is hit, and returns the answer.</summary>
    public bool Reassess(EntityUid uid)
    {
        return TryComp<MobLurkComponent>(uid, out var lurk) && Reassess((uid, lurk), _timing.CurTime);
    }

    private bool Reassess(Entity<MobLurkComponent> ent, TimeSpan now)
    {
        var senses = _senses.Sense(ent);
        ent.Comp.NextCheck = now + _ai.Pace(ent, senses?.SenseInterval ?? DefaultInterval);
        ent.Comp.Lurking = Evaluate(ent, senses, now);
        return ent.Comp.Lurking;
    }

    /// <summary>Gets the position the mob lurks from, when it lurks.</summary>
    public bool TryGetTarget(EntityUid uid, out MapCoordinates target)
    {
        target = MapCoordinates.Nullspace;
        if (!ShouldLurk(uid) || !TryComp<MobLurkComponent>(uid, out var lurk))
            return false;

        target = _ai.ToMap(lurk.Target);
        return true;
    }

    /// <summary>
    /// Commits a lurking mob at once, for a module that knows of an opening numob doesn't, such as its prey turning
    /// away or being held. Returns whether it was lurking.
    /// </summary>
    public bool Spring(EntityUid uid)
    {
        if (!TryComp<MobLurkComponent>(uid, out var lurk) || !lurk.Lurking)
            return false;

        Commit((uid, lurk), MobLurkCommit.Opening);
        return true;
    }

    /// <summary>Ends the lurk when no hiding point can be reached.</summary>
    public void NoPath(EntityUid uid)
    {
        if (TryComp<MobLurkComponent>(uid, out var lurk) && lurk.Lurking)
            Commit((uid, lurk), MobLurkCommit.NoPath);
    }

    /// <summary>Decides whether the mob keeps lurking, and commits it when a limit is hit.</summary>
    private bool Evaluate(Entity<MobLurkComponent> ent, MobSensesComponent? senses, TimeSpan now)
    {
        var lurk = ent.Comp;
        // A mob that cannot move, such as a plant, has nowhere to hide.
        if (TryComp<MovementSpeedModifierComponent>(ent, out var speed)
            && speed.CurrentSprintSpeed <= 0f)
            return false;

        MapCoordinates target;
        if (senses is { Hostile: not null })
        {
            target = _ai.ToMap(senses.HostilePosition);
        }
        else if (!_senses.TryGetAlert(ent, out target, out var kind) || kind != MobAlertKind.Contact)
        {
            if (!lurk.Lurking)
            {
                if (kind == MobAlertKind.Quiet && (!lurk.Committed || now - lurk.Since >= lurk.Patience))
                {
                    lurk.Aware = false;
                    lurk.Committed = false;
                    lurk.CloseSince = TimeSpan.Zero;
                }

                return false;
            }

            if (now - lurk.Since >= lurk.Patience)
            {
                _senses.Alert(ent, _ai.ToMap(lurk.Target));
                return Commit(ent, MobLurkCommit.Time);
            }

            target = _ai.ToMap(lurk.Target);
        }

        if (lurk.Committed)
            return false;

        var own = _transform.GetMapCoordinates(ent);
        if (target.MapId != own.MapId)
            return false;

        var distance = (target.Position - own.Position).Length();
        if (!lurk.Aware && distance > lurk.Notice)
            return false;

        if (!lurk.Aware)
        {
            lurk.Aware = true;
            lurk.Since = now;
            lurk.Entry = _ai.Anchor(target);
        }

        if (lurk.Group && GatherGroup(ent, own) > 1)
            return EvaluateGroup(ent, target, own, senses, now);

        if (now < lurk.HurtUntil)
            return Commit(ent, MobLurkCommit.Hurt);

        if ((senses?.Allies ?? 0) > lurk.MaxAllies)
            return Commit(ent, MobLurkCommit.Allies);

        if (now - lurk.Since >= lurk.Patience)
            return Commit(ent, MobLurkCommit.Time);

        // Close needs the hostile itself to be there, not the spot a lost or remembered one was last seen at.
        if (distance <= lurk.Range
            && (senses == null || IsThere(senses, own, lurk.Range))
            && (!lurk.LetPass || senses == null || MayClose(lurk, senses, own, lurk.Range, now)))
            return Commit(ent, MobLurkCommit.Close);

        if (GroupNear(ent, target, lurk.Range))
            return Commit(ent, MobLurkCommit.Allies);

        lurk.Target = _ai.Anchor(target);
        return true;
    }

    /// <summary>Fills the group list with the mob and its living allies in range that lurk as a group.</summary>
    private int GatherGroup(Entity<MobLurkComponent> ent, MapCoordinates own)
    {
        _group.Clear();
        _lurkers.Clear();
        _lookup.GetEntitiesInRange(own, ent.Comp.GroupRange, _lurkers);
        foreach (var other in _lurkers)
        {
            if (other.Owner == ent.Owner
                || other.Comp.Group
                && !other.Comp.Committed
                && _mobState.IsAlive(other)
                && _faction.IsEntityFriendly(ent.Owner, other.Owner))
                _group.Add(other);
        }

        return _group.Count;
    }

    /// <summary>
    /// A group waits until the target stands close to enough of its members, one of them is hit or time runs out.
    /// Then every member commits at once.
    /// </summary>
    private bool EvaluateGroup(Entity<MobLurkComponent> ent, MapCoordinates target, MapCoordinates own,
        MobSensesComponent? senses, TimeSpan now)
    {
        var lurk = ent.Comp;
        var reason = MobLurkCommit.None;
        if (now < lurk.HurtUntil)
            reason = MobLurkCommit.Hurt;
        else if (now - lurk.Since >= lurk.Patience)
            reason = MobLurkCommit.Time;
        else
        {
            var close = 0;
            foreach (var member in _group)
            {
                var position = _transform.GetMapCoordinates(member);
                if (position.MapId == target.MapId && (position.Position - target.Position).Length() <= lurk.Zone)
                    close++;
            }

            // A group that lets the first of several pass waits for the second to come close as well. The member
            // that knows of the most hostiles decides, so one that has only seen the first does not commit them all.
            if (close >= Math.Min(lurk.MinInReach, _group.Count)
                && GroupHasHostile(lurk.Zone)
                && (!lurk.LetPass
                    || MostAware(ent, senses) is not { } aware
                    || MayClose(lurk, aware, own, lurk.Zone, now)))
                reason = MobLurkCommit.Close;
        }

        if (reason == MobLurkCommit.None)
        {
            lurk.Target = _ai.Anchor(target);
            return true;
        }

        // The way in is where the target stood when the first member noticed it. The members nearest it go there.
        // The rest attack.
        var entry = target;
        var first = TimeSpan.MaxValue;
        foreach (var member in _group)
        {
            var seen = _ai.ToMap(member.Comp.Entry);
            if (!member.Comp.Aware || seen.MapId != target.MapId || member.Comp.Since >= first)
                continue;

            first = member.Comp.Since;
            entry = seen;
        }

        var blockers = (int) MathF.Floor(_group.Count * lurk.BlockShare);
        _distances.Clear();
        foreach (var member in _group)
        {
            _distances[member.Owner] = Distance(member, entry);
        }

        _group.Sort(_byDistance);
        for (var i = 0; i < _group.Count; i++)
        {
            var member = _group[i];
            if (i < blockers)
            {
                member.Comp.BlockPosition = _ai.Anchor(entry);
                member.Comp.BlockNoted = false;
                member.Comp.BlockArrived = false;
                member.Comp.BlockUntil = now + member.Comp.BlockTime;
            }

            if (member.Owner != ent.Owner)
            {
                _senses.Alert(member, target);
                member.Comp.NextCheck = TimeSpan.Zero;
                Commit(member, MobLurkCommit.Group);
            }
        }

        return Commit(ent, reason);
    }

    private float Distance(EntityUid uid, MapCoordinates point)
    {
        var position = _transform.GetMapCoordinates(uid);
        return position.MapId == point.MapId ? (position.Position - point.Position).LengthSquared() : float.MaxValue;
    }

    /// <summary>
    /// Whether the mob still has to go and stand in its target's way out. Ends when it gets there, is hit or the
    /// time is up.
    /// </summary>
    public bool TryGetBlock(EntityUid uid, out MapCoordinates position)
    {
        position = MapCoordinates.Nullspace;
        if (!TryComp<MobLurkComponent>(uid, out var lurk))
            return false;

        var block = _ai.ToMap(lurk.BlockPosition);
        if (block.MapId == MapId.Nullspace)
            return false;

        var now = _timing.CurTime;
        var own = _transform.GetMapCoordinates(uid);
        var reached = own.MapId == block.MapId
            && (own.Position - block.Position).Length() <= lurk.BlockReach;
        if (now >= lurk.BlockUntil
            || now < lurk.HurtUntil
            || own.MapId != block.MapId
            || reached && !lurk.HoldsExit)
        {
            lurk.BlockPosition = EntityCoordinates.Invalid;
            lurk.BlockArrived = false;
            return false;
        }

        // Once there it holds the way out for its hold time.
        if (reached && !lurk.BlockArrived)
        {
            lurk.BlockArrived = true;
            lurk.BlockUntil = now + lurk.HoldTime;
            _ai.Log(uid, MobDecisionKind.BlockHold, block);
        }

        // A hostile that comes up to the place is fought. The place is not given up, so the mob goes back to it
        // when the hostile backs off.
        if (TryComp<MobSensesComponent>(uid, out var senses)
            && senses.Hostile is { } hostile
            && Exists(hostile))
        {
            var there = _transform.GetMapCoordinates(hostile);
            if (there.MapId == block.MapId
                && (there.Position - block.Position).Length() <= lurk.HoldReach)
                return false;
        }

        position = block;
        return true;
    }

    /// <summary>Whether the mob stands on the place it holds, so it has nowhere to walk.</summary>
    public bool OnBlock(EntityUid uid)
    {
        return TryComp<MobLurkComponent>(uid, out var lurk)
            && lurk.BlockArrived
            && _ai.ToMap(lurk.BlockPosition) is { MapId: var map } block
            && map != MapId.Nullspace
            && (_transform.GetMapCoordinates(uid).Position - block.Position).Length() <= lurk.BlockReach;
    }

    /// <summary>Marks the mob's way to the place as found. True the first time, so it is logged once.</summary>
    public bool NoteBlock(EntityUid uid)
    {
        if (!TryComp<MobLurkComponent>(uid, out var lurk) || lurk.BlockNoted)
            return false;

        lurk.BlockNoted = true;
        return true;
    }

    /// <summary>Gives up the way out when no path leads there.</summary>
    public void EndBlock(EntityUid uid)
    {
        if (!TryComp<MobLurkComponent>(uid, out var lurk))
            return;

        lurk.BlockPosition = EntityCoordinates.Invalid;
        lurk.BlockArrived = false;
    }

    /// <summary>
    /// The senses that know of the most hostiles, among the mob's own and those of its allies in group range. A
    /// member that already committed still counts, so what it knew is not lost to the rest.
    /// </summary>
    private MobSensesComponent? MostAware(EntityUid uid, MobSensesComponent? own)
    {
        var best = own;
        foreach (var other in _lurkers)
        {
            if (other.Comp.Group
                && TryComp<MobSensesComponent>(other, out var senses)
                && senses.Known.Count > (best?.Known.Count ?? 0)
                && _mobState.IsAlive(other)
                && _faction.IsEntityFriendly(uid, other.Owner))
                best = senses;
        }

        return best;
    }

    /// <summary>
    /// Whether the mob's hostile really is within range of it. A lurker waits out of sight, so this goes by where
    /// the hostile is, not by whether it is seen, and a remembered spot with nobody on it does not count.
    /// </summary>
    private bool IsThere(MobSensesComponent senses, MapCoordinates own, float range)
    {
        if (senses.Hostile is not { } hostile || !Exists(hostile))
            return false;

        var position = _transform.GetMapCoordinates(hostile);
        return position.MapId == own.MapId && (position.Position - own.Position).Length() <= range;
    }

    /// <summary>Whether the hostile of a member of the mob's group really is within range of that member.</summary>
    private bool GroupHasHostile(float range)
    {
        foreach (var member in _group)
        {
            if (TryComp<MobSensesComponent>(member, out var senses)
                && IsThere(senses, _transform.GetMapCoordinates(member), range))
                return true;
        }

        return false;
    }

    /// <summary>
    /// With one hostile known, true once it has been close for the mob's wait, so a second has time to show up.
    /// With more known, true once two of them are within range.
    /// </summary>
    private bool MayClose(MobLurkComponent lurk, MobSensesComponent senses, MapCoordinates own, float range,
        TimeSpan now)
    {
        if (senses.Known.Count < 2)
        {
            if (lurk.CloseSince == TimeSpan.Zero)
                lurk.CloseSince = now;

            return now - lurk.CloseSince >= lurk.LetPassWait;
        }

        var close = 0;
        foreach (var known in senses.Known)
        {
            var position = _ai.ToMap(known.Position);
            if (position.MapId == own.MapId && (position.Position - own.Position).Length() <= range)
                close++;
        }

        return close >= 2;
    }

    /// <summary>Whether another living member of the mob's group stands within the range of the target.</summary>
    private bool GroupNear(EntityUid uid, MapCoordinates target, float range)
    {
        if (!_groups.TryGetKey(uid, out var key))
            return false;

        // Mobs near the target, not the whole group: every planet mob of one faction is one group.
        _nearby.Clear();
        _lookup.GetEntitiesInRange(target, range, _nearby);
        foreach (var other in _nearby)
        {
            if (other.Owner != uid
                && _mobState.IsAlive(other, other.Comp)
                && _groups.TryGetKey(other, out var theirs)
                && theirs == key)
                return true;
        }

        return false;
    }

    /// <summary>Stops lurking and commits to the fight. Always returns false.</summary>
    private bool Commit(Entity<MobLurkComponent> ent, MobLurkCommit reason)
    {
        ent.Comp.Committed = true;
        ent.Comp.CloseSince = TimeSpan.Zero;
        ent.Comp.Since = _timing.CurTime;
        ent.Comp.Lurking = false;
        _ai.Log(ent, MobDecisionKind.Lurk, _transform.GetMapCoordinates(ent), (float) reason);
        return false;
    }
}
