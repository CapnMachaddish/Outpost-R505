using System.Numerics;
using Content.Shared.Conveyor;
using Content.Shared.Mobs.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Performance;

/// <summary>Server cvars for <see cref="WGBeltJamSystem"/>.</summary>
[CVarDefs]
public sealed class WGBeltJamCVars
{
    /// <summary>Seconds a running belt may push something without moving it before it is put to sleep; 0 never does.</summary>
    public static readonly CVarDef<float> Seconds =
        CVarDef.Create("wg.physics.belt_jam_seconds", 10f, CVar.SERVERONLY);
}

/// <summary>
/// Puts things jammed on a conveyor belt to sleep. A belt stops pushing into a wall, but not into a directional window
/// on its own tile, whose centre isn't ahead of the item. A pile of trash there jitters, never still enough for the solver
/// or <see cref="WGJamSleepSystem"/>, and is simulated all round.
/// </summary>
public sealed partial class WGBeltJamSystem : EntitySystem
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>How long something stays asleep before it gets another try, in case its way was cleared without waking it.</summary>
    private static readonly TimeSpan Retry = TimeSpan.FromMinutes(1);

    /// <summary>How far something has to get to count as moving; a jammed item jitters in place.</summary>
    private const float MovedDistance = 0.25f;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private EntityQuery<JointComponent> _jointQuery;
    private EntityQuery<MobStateComponent> _mobQuery;

    private Dictionary<EntityUid, Conveyed> _last = new();
    private Dictionary<EntityUid, Conveyed> _current = new();
    private readonly List<Entity<PhysicsComponent>> _jammed = new();
    private readonly List<EntityUid> _retry = new();
    private float _seconds;
    private TimeSpan _next;

    /// <summary>Where something on a belt was first seen, and since when it has been there or asleep.</summary>
    private record struct Conveyed(EntityUid Parent, Vector2 Position, TimeSpan Since, bool Asleep);

    public override void Initialize()
    {
        base.Initialize();
        _jointQuery = GetEntityQuery<JointComponent>();
        _mobQuery = GetEntityQuery<MobStateComponent>();
        Subs.CVar(_cfg, WGBeltJamCVars.Seconds, OnSecondsChanged, true);
    }

    private void OnSecondsChanged(float seconds)
    {
        _seconds = seconds;

        // What was seen before it was turned off says nothing about what has happened since.
        _last.Clear();
    }

    public override void Update(float frameTime)
    {
        if (_seconds <= 0f || _timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        CheckBelts();
    }

    private void CheckBelts()
    {
        var now = _timing.CurTime;
        _current.Clear();
        _jammed.Clear();
        _retry.Clear();
        var query = EntityQueryEnumerator<ConveyedComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var body, out var xform))
        {
            if (_mobQuery.HasComp(uid) || _jointQuery.TryComp(uid, out var joints) && joints.JointCount > 0)
                continue;

            var fresh = new Conveyed(xform.ParentUid, xform.LocalPosition, now, !body.Awake);
            if (!_last.TryGetValue(uid, out var last)
                || last.Asleep != fresh.Asleep
                || last.Parent != fresh.Parent
                || (last.Position - fresh.Position).Length() > MovedDistance)
            {
                _current[uid] = fresh;
                continue;
            }

            _current[uid] = last;
            if (!body.Awake)
            {
                if (now - last.Since >= Retry)
                    _retry.Add(uid);
            }
            else if (now - last.Since >= TimeSpan.FromSeconds(_seconds) && body.SleepingAllowed)
            {
                _jammed.Add((uid, body));
            }
        }

        foreach (var ent in _jammed)
        {
            _physics.SetAwake(ent, false);

            // So that whatever wakes it before the next check starts it afresh.
            _current[ent] = _current[ent] with { Since = now, Asleep = true };
        }

        foreach (var uid in _retry)
        {
            _physics.WakeBody(uid);
        }

        (_last, _current) = (_current, _last);
    }
}
