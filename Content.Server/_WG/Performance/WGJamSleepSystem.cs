using System.Numerics;
using Content.Shared.Conveyor;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Performance;

/// <summary>Server cvars for <see cref="WGJamSleepSystem"/>.</summary>
[CVarDefs]
public sealed class WGJamSleepCVars
{
    /// <summary>Seconds a body lies still but awake before it is put to sleep; 0 leaves every body to the solver.</summary>
    public static readonly CVarDef<float> Seconds =
        CVarDef.Create("wg.physics.jam_sleep_seconds", 5f, CVar.SERVERONLY);
}

/// <summary>
/// Puts jammed bodies to sleep. The solver lets a body sleep only once its overlaps are pushed apart, so an item pinched
/// between two walls lies still, awake, for the rest of the round and is solved every tick. Items piled up without
/// gravity, or driven into a hull, never lie still at all: they push each other about on the spot.
/// </summary>
public sealed partial class WGJamSleepSystem : EntitySystem
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    /// <summary>How long an item must jitter on the spot before it is put to sleep.</summary>
    private static readonly TimeSpan JitterTime = TimeSpan.FromSeconds(10);

    /// <summary>How far an item has to get, on whatever it rests on, to count as moving.</summary>
    private const float JitterDistance = 0.1f;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private EntityQuery<JointComponent> _jointQuery;
    private EntityQuery<MapGridComponent> _gridQuery;
    private EntityQuery<ItemComponent> _itemQuery;
    private EntityQuery<MobStateComponent> _mobQuery;
    private EntityQuery<ConveyedComponent> _conveyedQuery;

    private readonly List<Entity<PhysicsComponent>> _jammed = new();

    /// <summary>Where each item now jostling others was first seen, and when.</summary>
    private Dictionary<EntityUid, (EntityUid Parent, Vector2 Position, TimeSpan Since)> _jostling = new();
    private Dictionary<EntityUid, (EntityUid Parent, Vector2 Position, TimeSpan Since)> _wasJostling = new();
    private float _seconds;
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        _jointQuery = GetEntityQuery<JointComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();
        _itemQuery = GetEntityQuery<ItemComponent>();
        _mobQuery = GetEntityQuery<MobStateComponent>();
        _conveyedQuery = GetEntityQuery<ConveyedComponent>();
        Subs.CVar(_cfg, WGJamSleepCVars.Seconds, value => _seconds = value, true);
    }

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        SleepJammed();
    }

    /// <summary>Puts every jammed body to sleep now; returns how many.</summary>
    public int SleepJammed()
    {
        // A body sleeps after physics.timetosleep at rest, so one still awake long after that can't sleep by itself.
        if (_seconds <= 0f || !_cfg.GetCVar(CVars.SleepAllowed))
            return 0;

        _jammed.Clear();
        (_jostling, _wasJostling) = (_wasJostling, _jostling);
        _jostling.Clear();
        foreach (var (uid, body, xform) in _physics.AwakeBodies)
        {
            if (!body.SleepingAllowed
                || body.ContactCount == 0
                || _gridQuery.HasComp(uid)
                || _jointQuery.TryComp(uid, out var joints) && joints.JointCount > 0)
                continue;

            if (body.SleepTime >= _seconds || Jitters(uid, xform))
                _jammed.Add((uid, body));
        }

        foreach (var ent in _jammed)
        {
            if (!TerminatingOrDeleted(ent))
                _physics.SetAwake(ent, false);
        }

        var count = _jammed.Count;
        _jammed.Clear();
        return count;
    }

    /// <summary>
    /// Whether an item has been touching something and going nowhere for <see cref="JitterTime"/>. One put to sleep stays
    /// noted until the next check, so a pile whose last item wakes the rest goes back to sleep whole.
    /// </summary>
    private bool Jitters(EntityUid uid, TransformComponent xform)
    {
        // Belts push what they carry, and WGBeltJamSystem looks after that.
        if (!_itemQuery.HasComp(uid) || _mobQuery.HasComp(uid) || _conveyedQuery.HasComp(uid) || !Touching(uid))
            return false;

        var now = _timing.CurTime;
        if (!_wasJostling.TryGetValue(uid, out var first)
            || first.Parent != xform.ParentUid
            || (first.Position - xform.LocalPosition).LengthSquared() > JitterDistance * JitterDistance)
            first = (xform.ParentUid, xform.LocalPosition, now);

        _jostling[uid] = first;
        return now - first.Since >= JitterTime;
    }

    private bool Touching(EntityUid uid)
    {
        var contacts = _physics.GetContacts(uid);
        while (contacts.MoveNext(out var contact))
        {
            if (contact.IsTouching && contact.Hard)
                return true;
        }

        return false;
    }
}
