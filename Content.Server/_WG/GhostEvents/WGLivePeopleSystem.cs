using System.Numerics;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._WG.GhostEvents;

/// <summary>
/// One living player at the last look. <paramref name="Place"/> is the site's signal when they are at a planetary site,
/// else the ship or station they are aboard, else nothing.
/// </summary>
public readonly record struct WGLivePerson(EntityUid Uid, EntityUid? Grid, EntityUid Map, Vector2 Position, EntityUid? Place);

/// <summary>
/// Raised, by ref and broadcast, after each look at the living players: every source reports what goes on now, for
/// <paramref name="Lasts"/>, which is a little past the next look.
/// </summary>
[ByRefEvent]
public readonly record struct WGLiveEventSampleEvent(TimeSpan Now, TimeSpan Lasts);

/// <summary>
/// Looks at where the living players are every few seconds, once for every source of live events. It goes through the
/// sessions, never through the world's mobs, and leaves out whoever a ghost could not see: the stealthed, and anyone
/// aboard a cloaked ship.
/// </summary>
public sealed partial class WGLivePeopleSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private TransformSystem _transform = default!;

    /// <summary>Visibility below which a stealthed body can't be examined, so isn't told of.</summary>
    private const float SeenAt = 0.5f;

    private readonly List<WGLivePerson> _people = new();
    private readonly Dictionary<EntityUid, WGLivePerson> _byUid = new();
    private readonly Dictionary<EntityUid, int> _aboard = new();
    private bool _enabled;
    private TimeSpan _interval;
    private TimeSpan _next;

    /// <summary>The living players at the last look.</summary>
    public IReadOnlyList<WGLivePerson> People => _people;

    /// <summary>How many of them are aboard each grid.</summary>
    public IReadOnlyDictionary<EntityUid, int> Aboard => _aboard;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            Forget();
            _next = TimeSpan.Zero;
        });
        Subs.CVar(_cfg, WGLiveEventCVars.SampleSeconds, value => _interval = TimeSpan.FromSeconds(MathF.Max(1f, value)), true);
        Subs.CVar(_cfg, WGLiveEventCVars.Enabled, value =>
        {
            _enabled = value;
            Forget();
        }, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_enabled && _timing.CurTime >= _next)
            Sample();
    }

    /// <summary>Looks now, and has every source report.</summary>
    public void Sample()
    {
        var now = _timing.CurTime;
        _next = now + _interval;
        Look();
        var ev = new WGLiveEventSampleEvent(now, _interval * 1.5);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>The living player this body was at the last look, if it was one.</summary>
    public bool TryGetPerson(EntityUid uid, out WGLivePerson person)
    {
        return _byUid.TryGetValue(uid, out person);
    }

    /// <summary>How many living players are aboard a grid.</summary>
    public int CountAboard(EntityUid grid)
    {
        return _aboard.GetValueOrDefault(grid);
    }

    /// <summary>Whether stealth hides a body from whoever looks at it.</summary>
    public bool Unseen(EntityUid uid)
    {
        return TryComp<StealthComponent>(uid, out var stealth) && _stealth.GetVisibility(uid, stealth) < SeenAt;
    }

    /// <summary>Whether a ghost may not be told of something: a stealthed body, a cloaked ship, or anything aboard one.</summary>
    public bool Hidden(EntityUid uid)
    {
        return Unseen(uid) || Cloaked(uid) || TryComp(uid, out TransformComponent? xform) && xform.GridUid is { } grid && Cloaked(grid);
    }

    private void Look()
    {
        Forget();
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { Valid: true } uid || TerminatingOrDeleted(uid)
                || !TryComp<MobStateComponent>(uid, out var state) || _mobState.IsDead(uid, state) || HasComp<GhostComponent>(uid))
                continue;

            var xform = Transform(uid);
            if (xform.MapUid is not { } map || Paused(uid) || Hidden(uid))
                continue;

            var person = new WGLivePerson(uid, xform.GridUid, map, _transform.GetWorldPosition(xform), PlaceOf(xform));
            _people.Add(person);
            _byUid[uid] = person;
            if (xform.GridUid is { } grid)
                _aboard[grid] = _aboard.GetValueOrDefault(grid) + 1;
        }
    }

    private void Forget()
    {
        _people.Clear();
        _byUid.Clear();
        _aboard.Clear();
    }
}
