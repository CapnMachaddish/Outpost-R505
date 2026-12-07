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
/// between two walls lies still, awake, for the rest of the round and is solved every tick.
/// </summary>
public sealed class WGJamSleepSystem : EntitySystem
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private EntityQuery<JointComponent> _jointQuery;
    private EntityQuery<MapGridComponent> _gridQuery;

    private readonly List<Entity<PhysicsComponent>> _jammed = new();
    private float _seconds;
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        _jointQuery = GetEntityQuery<JointComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();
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
        foreach (var (uid, body, _) in _physics.AwakeBodies)
        {
            if (body.SleepTime < _seconds
                || !body.SleepingAllowed
                || body.ContactCount == 0
                || _gridQuery.HasComp(uid)
                || _jointQuery.TryComp(uid, out var joints) && joints.JointCount > 0)
                continue;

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
}
