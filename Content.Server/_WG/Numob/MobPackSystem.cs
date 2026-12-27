using Content.Server.NPC.Pathfinding;
using Content.Server.NPC.Systems;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Content.Shared.NPC.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob;

/// <summary>Spaces pack mobs of one group in slots around their hostile and decides when each one stops shadowing.</summary>
public sealed partial class MobPackSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private NumobSystem _ai = default!;
    [Dependency] private MobGroupSystem _groups = default!;
    [Dependency] private MobSensesSystem _senses = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(0.5);
    private static readonly float[] SlotTurns = { 0f, 15f, -15f, 30f, -30f, 45f, -45f, 60f, -60f, 75f, -75f, 90f, -90f };
    private const int SlotShrinkSteps = 2;

    private readonly List<Entity<MobPackComponent>> _members = new();
    private readonly HashSet<Entity<MobPackComponent>> _nearby = new();
    private readonly List<(float Side, EntityUid Uid)> _sides = new();
    private readonly List<float> _offsets = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobPackComponent, DamageChangedEvent>(OnDamageChanged);

        // Decides on what the sense pass just saw, before the NPCs plan on it.
        UpdatesAfter.Add(typeof(MobSensesSystem));
        UpdatesBefore.Add(typeof(NPCSystem));
    }

    /// <summary>Re-decides each awake pack mob's shadowing once per sense interval, so the precondition only reads it.</summary>
    public override void Update(float frameTime)
    {
        if (!_ai.Running)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MobPackComponent, ActiveNPCComponent, NumobComponent>();
        while (query.MoveNext(out var uid, out var pack, out _, out var ai))
        {
            if (ai.Live && now >= pack.NextCheck)
                Reassess((uid, pack), now);
        }
    }

    private void OnDamageChanged(Entity<MobPackComponent> ent, ref DamageChangedEvent args)
    {
        if (_ai.Running && args.DamageIncreased && _ai.TryAttacker(ent.Owner, args.Origin, out _))
            ent.Comp.HurtUntil = _timing.CurTime + ent.Comp.ShadowTime;
    }

    /// <summary>Whether the mob shadows its hostile, as the update last decided. Reading it changes nothing.</summary>
    public bool ShouldShadow(EntityUid uid)
    {
        return TryComp<MobPackComponent>(uid, out var pack) && pack.Shadowing;
    }

    /// <summary>Decides now whether the mob shadows, placing its slot or committing it, and returns the answer.</summary>
    public bool Reassess(EntityUid uid)
    {
        return TryComp<MobPackComponent>(uid, out var pack) && Reassess((uid, pack), _timing.CurTime);
    }

    private bool Reassess(Entity<MobPackComponent> ent, TimeSpan now)
    {
        var senses = _senses.Sense(ent);
        ent.Comp.NextCheck = now + _ai.Pace(ent, senses?.SenseInterval ?? DefaultInterval);
        ent.Comp.Shadowing = Evaluate(ent, senses, now);
        return ent.Comp.Shadowing;
    }

    /// <summary>Gets the shadowing mob's slot and its hostile's position.</summary>
    public bool TryGetSlot(EntityUid uid, out MapCoordinates slot, out MapCoordinates target)
    {
        slot = MapCoordinates.Nullspace;
        target = MapCoordinates.Nullspace;
        if (!ShouldShadow(uid)
            || !TryComp<MobPackComponent>(uid, out var pack)
            || pack.Target is not { } hostile
            || !Exists(hostile))
            return false;

        slot = _ai.ToMap(pack.Slot);
        target = _transform.GetMapCoordinates(hostile);
        return slot.MapId != MapId.Nullspace && slot.MapId == target.MapId;
    }

    /// <summary>
    /// Commits a shadowing mob at once, for a module that knows of an opening numob doesn't. Its packmates on the
    /// same hostile follow at their next check. Returns whether it was shadowing.
    /// </summary>
    public bool Spring(EntityUid uid)
    {
        if (!TryComp<MobPackComponent>(uid, out var pack) || !pack.Shadowing)
            return false;

        Commit((uid, pack), MobPackCommit.Opening);
        return true;
    }

    /// <summary>Makes a shadowing mob attack when its slot cannot be reached.</summary>
    public void NoPath(EntityUid uid)
    {
        if (TryComp<MobPackComponent>(uid, out var pack) && pack.Shadowing)
            Commit((uid, pack), MobPackCommit.NoPath);
    }

    /// <summary>Places the mob's slot and decides whether it keeps shadowing or commits when a limit is hit.</summary>
    private bool Evaluate(Entity<MobPackComponent> ent, MobSensesComponent? senses, TimeSpan now)
    {
        var uid = ent.Owner;
        var pack = ent.Comp;
        if (senses is not { Hostile: { } target })
        {
            pack.Target = null;
            pack.Committed = false;
            pack.InSlot = false;
            pack.HasBase = false;
            return false;
        }

        if (target != pack.Target)
        {
            pack.Target = target;
            pack.Since = now;
            pack.Committed = false;
            pack.InSlot = false;
            pack.HasBase = false;
            pack.TellUntil = TimeSpan.Zero;
        }

        if (pack.Committed || !senses.HostileVisible)
            return false;

        var own = _transform.GetMapCoordinates(uid);
        var centre = _ai.ToMap(senses.HostilePosition);
        if (centre.MapId != own.MapId)
            return false;

        if (now < pack.HurtUntil)
            return Commit(ent, MobPackCommit.Hurt);

        if (now - pack.Since >= pack.ShadowTime)
            return Commit(ent, MobPackCommit.Time);

        if (senses.HostileDistance <= pack.CommitRange)
            return Commit(ent, MobPackCommit.Close);

        _members.Clear();
        if (_groups.TryGetKey(uid, out var key))
        {
            // Pack mobs near the hostile, not the whole group: every planet mob of one faction is one group.
            var reach = pack.ShadowRange * 2f + pack.SlotTolerance;
            _nearby.Clear();
            _lookup.GetEntitiesInRange(centre, reach, _nearby);
            foreach (var (other, theirs) in _nearby)
            {
                if (other == uid
                    || theirs.Target != target
                    || !_mobState.IsAlive(other)
                    || !_groups.TryGetKey(other, out var otherKey)
                    || otherKey != key)
                    continue;

                var at = _transform.GetMapCoordinates(other);
                if (at.MapId != centre.MapId || (at.Position - centre.Position).Length() > reach)
                    continue;

                if (theirs.Committed)
                    return Commit(ent, MobPackCommit.Ally);

                _members.Add((other, theirs));
            }
        }

        var toOwn = own.Position - centre.Position;
        Angle angle;
        if (_members.Count == 0)
        {
            var side = (uid.Id & 1) == 0 ? 1f : -1f;
            angle = toOwn.ToAngle() + Angle.FromDegrees(pack.Spread * side);
        }
        else
        {
            // The lowest-uid pack member leads. The others take alternating offsets from its bearing, assigned in
            // order of their own bearing, so nobody crosses over.
            _members.Add(ent);
            _members.Sort(static (a, b) => a.Owner.Id.CompareTo(b.Owner.Id));
            var leader = _members[0];
            var frame = CompOrNull<MobSensesComponent>(leader.Owner)?.HostilePosition ?? senses.HostilePosition;
            if (!leader.Comp.HasBase)
            {
                var bearing = _transform.GetMapCoordinates(leader).Position - centre.Position;
                leader.Comp.Base = _ai.AnchorDirection(frame, bearing).ToAngle();
                leader.Comp.HasBase = true;
            }

            var leaderBase = _ai.ToWorldDirection(frame, leader.Comp.Base.ToVec()).ToAngle();

            var spread = MathF.Min(pack.Spread, 360f / _members.Count);
            var offset = 0f;
            if (leader.Owner != uid)
            {
                _sides.Clear();
                _offsets.Clear();
                for (var i = 1; i < _members.Count; i++)
                {
                    var member = _members[i];
                    var memberPos = member.Owner == uid ? own.Position : _transform.GetMapCoordinates(member).Position;
                    var side = (float) Angle.ShortestDistance(leaderBase, (memberPos - centre.Position).ToAngle()).Degrees;
                    _sides.Add((side, member.Owner));
                    _offsets.Add(spread * ((i + 1) / 2) * (i % 2 == 1 ? 1f : -1f));
                }

                _sides.Sort(static (a, b) => a.Side != b.Side ? a.Side.CompareTo(b.Side) : a.Uid.Id.CompareTo(b.Uid.Id));
                _offsets.Sort();
                for (var i = 0; i < _sides.Count; i++)
                {
                    if (_sides[i].Uid == uid)
                        offset = _offsets[i];
                }
            }

            angle = leaderBase + Angle.FromDegrees(offset);
        }

        var slot = FindSlot(centre, angle, pack.ShadowRange);
        pack.Slot = _ai.Anchor(slot);
        pack.InSlot = (own.Position - slot.Position).Length() <= pack.SlotTolerance;

        if (_members.Count - 1 < pack.MinAllies)
            return true;

        foreach (var member in _members)
        {
            if (!member.Comp.InSlot)
                return true;
        }

        if (pack.Tell > TimeSpan.Zero)
        {
            if (pack.TellUntil == TimeSpan.Zero)
            {
                foreach (var member in _members)
                {
                    member.Comp.TellUntil = now + pack.Tell;
                }
            }

            if (now < pack.TellUntil)
                return true;
        }

        return Commit(ent, MobPackCommit.Ready);
    }

    /// <summary>The slot at the bearing and range, or the first free spot turning up to 90 degrees and moving in.</summary>
    private MapCoordinates FindSlot(MapCoordinates centre, Angle angle, float range)
    {
        var first = new MapCoordinates(centre.Position + angle.ToVec() * range, centre.MapId);
        for (var shrink = 0; shrink <= SlotShrinkSteps; shrink++)
        {
            var distance = MathF.Max(range - shrink, 1f);
            foreach (var turn in SlotTurns)
            {
                var point = new MapCoordinates(centre.Position + (angle + Angle.FromDegrees(turn)).ToVec() * distance,
                    centre.MapId);
                if (_pathfinding.GetPoly(_ai.ToGridCoordinates(point)) is { Data.IsFreeSpace: true } poly
                    && (poly.Data.Flags & PathfindingBreadcrumbFlag.Hazard) == 0)
                    return point;
            }
        }

        return first;
    }

    /// <summary>Stops shadowing and commits to the attack. Always returns false.</summary>
    private bool Commit(Entity<MobPackComponent> ent, MobPackCommit reason)
    {
        ent.Comp.Committed = true;
        ent.Comp.Shadowing = false;
        _ai.Log(ent, MobDecisionKind.Pack, _transform.GetMapCoordinates(ent), (float) reason);
        return false;
    }
}
