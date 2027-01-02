using System.Linq;
using Content.Server._WG.Planets;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Load;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.EUI;
using Content.Server.Popups;
using Content.Shared._WG.Birds;
using Content.Shared._WG.Wolfden;
using Content.Shared._WG.Wolfmed.Life;
using Content.Shared.Ghost;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfden.Events;

/// <summary>
/// The storyteller: now and then something happens where people are. Calm and strange things come by themselves. Dangerous
/// ones only a gamemaster begins, and everybody there is asked first.
/// </summary>
public sealed partial class WGDenEventSystem : EntitySystem
{
    [Dependency] private EuiManager _euis = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDenSystem _den = default!;
    [Dependency] private WGPlanetWeatherSystem _weather = default!;
    [Dependency] private WGShardLoadSystem _load = default!;
    [Dependency] private WGShardSystem _shards = default!;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(2);

    /// <summary>How long somebody has to say whether they stay for a dangerous event. Silence is a no.</summary>
    private static readonly TimeSpan AnswerWithin = TimeSpan.FromSeconds(30);

    /// <summary>Below this much daylight it is night.</summary>
    private const double Dark = 0.5;

    /// <summary>Tiles within which what came with an event stays for somebody's sake.</summary>
    private const float Near = 16f;

    /// <summary>When something happens next in each zone with people in it.</summary>
    private readonly Dictionary<WGShard, TimeSpan> _next = new();
    private readonly List<Question> _questions = new();
    private TimeSpan _nextLook;
    private bool _enabled;

    /// <summary>A dangerous event that waits for everybody's answer.</summary>
    private sealed record Question(WGShard Shard, WGDenEventPrototype Event, TimeSpan Until, Dictionary<ICommonSession, bool?> Answers, List<WolfmedChoiceEui> Windows);

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGDenCVars.Enabled, value => _enabled = value, true);
        SubscribeLocalEvent<WGDenEventThingComponent, EntParentChangedMessage>(OnThingMoved);
    }

    /// <summary>The events that could begin in a zone by themselves now.</summary>
    public List<WGDenEventPrototype> Fitting(WGShard shard)
    {
        var people = Players(shard).Count;
        return _proto.EnumeratePrototypes<WGDenEventPrototype>()
            .Where(one => one.Tone != WGDenTone.Dangerous && one.Weight > 0 && people >= one.LeastPeople && CanBe(one, shard) && (!one.Night || IsNight(shard)))
            .OrderBy(one => one.ID, StringComparer.Ordinal).ToList();
    }

    private static bool CanBe(WGDenEventPrototype one, WGShard shard) => one.Kinds.Count == 0 || one.Kinds.Contains(shard.Kind);

    /// <summary>
    /// Begins an event in a zone. False if nobody is there or it can't happen there. For a dangerous one everybody is asked
    /// first, and it begins once all have answered.
    /// </summary>
    public bool Begin(WGShard shard, WGDenEventPrototype one)
    {
        if (!_enabled || !_shards.IsOpen(shard) || !CanBe(one, shard) || Players(shard) is not { Count: > 0 } players)
            return false;
        if (one.Tone != WGDenTone.Dangerous)
            return Start(shard, one);

        // Whoever wants none of it is led to the hub, so it can't be there.
        if (shard.Map == _den.HubMap || _questions.Exists(question => question.Shard == shard))
            return false;

        var asked = new Question(shard, one, _timing.CurTime + AnswerWithin, players.ToDictionary(player => player, _ => (bool?) null), new());
        _questions.Add(asked);
        foreach (var player in players)
        {
            var eui = new WolfmedChoiceEui(new WolfmedChoiceEuiState(Loc.GetString("wg-den-danger-title"), Loc.GetString("wg-den-danger-text", ("event", Loc.GetString(one.Name))),
                Loc.GetString("wg-den-danger-stay"), Loc.GetString("wg-den-danger-leave")), stays => asked.Answers[player] = stays);
            asked.Windows.Add(eui);
            _euis.OpenEui(eui, player);
        }

        return true;
    }

    /// <summary>Answers for somebody who was asked whether they stay. False if they weren't.</summary>
    internal bool Answer(ICommonSession player, bool stays)
    {
        if (_questions.Find(question => question.Answers.ContainsKey(player)) is not { } asked)
            return false;

        asked.Answers[player] = stays;
        return true;
    }

    private bool Start(WGShard shard, WGDenEventPrototype one)
    {
        if (shard.Map is not { } map)
            return false;

        var people = Players(shard).ConvertAll(player => player.AttachedEntity!.Value);
        var scene = new WGDenEventScene(map, people, TimeSpan.FromMinutes(one.Minutes), new Random(_random.Next()));
        foreach (var part in one.Parts)
        {
            foreach (var thing in WithFlocks(part.Begin(EntityManager, scene).ToList()))
            {
                // A spawner leaves something else in its place.
                if (!TerminatingOrDeleted(thing))
                    EnsureComp<WGDenEventThingComponent>(thing).Until = _timing.CurTime + scene.Lasts;
            }
        }

        if (one.Says is { } says)
        {
            foreach (var who in people)
            {
                _popup.PopupEntity(Loc.GetString(says), who, who, PopupType.Medium);
            }
        }

        Log.Info($"{one.ID} begins in {shard}, with {people.Count} there.");
        return true;
    }

    /// <summary>Adds the birds that came with those that lead a flock.</summary>
    private List<EntityUid> WithFlocks(List<EntityUid> came)
    {
        if (!came.Exists(HasComp<WGBirdComponent>))
            return came;

        var all = new List<EntityUid>(came);
        var birds = AllEntityQuery<WGBirdComponent>();
        while (birds.MoveNext(out var uid, out var bird))
        {
            if (bird.Leader is { } leader && came.Contains(leader))
                all.Add(uid);
        }

        return all;
    }

    /// <summary>What somebody picks up or puts away is theirs from then on.</summary>
    private void OnThingMoved(Entity<WGDenEventThingComponent> ent, ref EntParentChangedMessage args)
    {
        if (!TerminatingOrDeleted(ent) && args.Transform.ParentUid.IsValid() && args.Transform.ParentUid != args.Transform.MapUid)
            RemCompDeferred<WGDenEventThingComponent>(ent);
    }

    /// <summary>The players in a zone who are alive and no ghosts.</summary>
    private List<ICommonSession> Players(WGShard shard)
    {
        var players = new List<ICommonSession>();
        if (shard.Map is not { } map)
            return players;

        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var actor, out var xform))
        {
            if (xform.MapUid == map && !HasComp<GhostComponent>(uid) && !_mobs.IsDead(uid))
                players.Add(actor.PlayerSession);
        }

        return players;
    }

    private bool IsNight(WGShard shard)
    {
        return shard.Map is { } map && TryComp<LightCycleComponent>(map, out var cycle)
               && SharedLightCycleSystem.CalculateLightLevel(cycle, (float) _weather.CycleTime(map, cycle).TotalSeconds) < Dark;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_enabled || _timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookEvery;
        BeginPlanned();
        Settle();
        TakeBack();
        Tell();
    }

    /// <summary>Lets something happen where its time has come.</summary>
    private void Tell()
    {
        var minutes = _cfg.GetCVar(WGDenCVars.EventMinutes);
        foreach (var gone in _next.Keys.Where(shard => shard.Map is not { } map || !_shards.IsInhabited(map)).ToList())
        {
            _next.Remove(gone);
        }

        if (minutes <= 0 || _load.Step >= WGShardLoadStep.Quiet)
            return;

        foreach (var shard in _shards.Shards.ToList())
        {
            if (!_shards.IsOpen(shard) || !_shards.IsInhabited(shard.Map!.Value))
                continue;

            if (!_next.TryGetValue(shard, out var due))
            {
                _next[shard] = Due(minutes);
                continue;
            }

            if (_timing.CurTime < due)
                continue;

            _next[shard] = Due(minutes);
            if (Fitting(shard) is not { Count: > 0 } fitting)
                continue;

            var left = _random.NextFloat() * fitting.Sum(one => one.Weight);
            Start(shard, fitting.Find(one => (left -= one.Weight) <= 0) ?? fitting[^1]);
        }
    }

    private TimeSpan Due(float minutes) => _timing.CurTime + TimeSpan.FromMinutes(minutes * _random.NextFloat(0.5f, 1.5f));

    /// <summary>Begins dangerous events once everybody has answered, without those who don't want to be there.</summary>
    private void Settle()
    {
        foreach (var asked in _questions.ToList())
        {
            if (_timing.CurTime < asked.Until && asked.Answers.Any(answer => answer.Value == null && answer.Key.AttachedEntity is not null))
                continue;

            _questions.Remove(asked);
            asked.Windows.ForEach(window => window.Withdraw());

            // Whoever came after the question was put hasn't said yes either.
            var away = Players(asked.Shard).Where(player => asked.Answers.GetValueOrDefault(player) != true).ToList();
            if (away.Exists(player => !_den.LeadToHub(player.AttachedEntity!.Value)) || !Begins(asked))
                Log.Warning($"{asked.Event.ID} doesn't begin in {asked.Shard}: somebody there doesn't want it and couldn't be led away, or nobody is left.");
        }
    }

    private bool Begins(Question asked) => _shards.IsOpen(asked.Shard) && Players(asked.Shard).Count > 0 && Start(asked.Shard, asked.Event);

    /// <summary>Ends all events there are. What came with them goes once nobody is near.</summary>
    internal void EndAll()
    {
        var query = EntityQueryEnumerator<WGDenEventThingComponent>();
        while (query.MoveNext(out _, out var thing))
        {
            thing.Until = TimeSpan.Zero;
        }
    }

    /// <summary>Takes away what came with events that are over, where nobody sees it.</summary>
    private void TakeBack()
    {
        var query = EntityQueryEnumerator<WGDenEventThingComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var thing, out var xform))
        {
            if (_timing.CurTime >= thing.Until && !SomebodyNear(xform))
                QueueDel(uid);
        }
    }

    private bool SomebodyNear(TransformComponent at)
    {
        var place = _transform.GetWorldPosition(at);
        var query = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (xform.MapUid == at.MapUid && (_transform.GetWorldPosition(xform) - place).Length() < Near)
                return true;
        }

        return false;
    }
}
