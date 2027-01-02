using System.Linq;
using System.Numerics;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared.Mind.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.Wolfden;

/// <summary>What a hub is to be: everything about it follows from this.</summary>
public readonly record struct WGDenHub(int Season, int Number, ProtoId<WGHubFormPrototype> Form, WGHubFolk Folk);

/// <summary>Raised when a hub is there to walk around in.</summary>
[ByRefEvent]
public readonly record struct WGDenHubReadyEvent(EntityUid Map, WGDenHub Hub);

/// <summary>
/// Keeps one hub up: a place that is different after every restart but for its middle. It is a zone that is never saved
/// (<c>WGShardDenHub</c>).
/// </summary>
public sealed partial class WGDenSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGShardSystem _shards = default!;

    public static readonly ProtoId<WGShardKindPrototype> HubKind = "WGShardDenHub";

    /// <summary>How likely each sort of crowd is.</summary>
    private static readonly (WGHubFolk Folk, float Weight)[] Crowds =
    {
        (WGHubFolk.Residents, 0.4f), (WGHubFolk.Few, 0.3f), (WGHubFolk.PlayersOnly, 0.3f),
    };

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    /// <summary>How long after a hub could not be made the next is tried.</summary>
    private static readonly TimeSpan TryAgain = TimeSpan.FromMinutes(1);

    private WGShard? _hub;

    /// <summary>The hub that is being built, and what it is to be.</summary>
    private WGShard? _next;
    private WGDenHub _nextIs;

    private TimeSpan _nextLook;
    private TimeSpan _notBefore;
    private bool _enabled;

    /// <summary>The map of the hub while there is one to walk around in.</summary>
    public EntityUid? HubMap => _hub is { State: WGShardState.Awake, Map: { } map } && Exists(map) ? map : null;

    /// <summary>The zone of the hub there is, and the one that is being built to take its place.</summary>
    public WGShard? HubZone => _hub;
    public WGShard? NextHubZone => _next;

    /// <summary>What the hub there is now was made of.</summary>
    public WGDenHub? Hub => CompOrNull<WGDenHubComponent>(HubMap)?.Hub;

    /// <summary>What the hub that is being built will be.</summary>
    public WGDenHub? Building => _next != null ? _nextIs : null;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGDenCVars.Enabled, value => _enabled = value, true);
        SubscribeLocalEvent<WGShardStateChangedEvent>(OnShard);
        SubscribeLocalEvent<WGShardReturnAttemptEvent>(OnReturnAttempt);
        InitializeStone();
        InitializeGates();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        ShutdownStone();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_enabled || _timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookEvery;
        UpdateStones();

        // A hub that is on no list any more is none, however that came about.
        if (_hub is { } hub && !IsKnown(hub))
            _hub = null;
        if (_next is { } next && !IsKnown(next))
            _next = null;

        if (_hub == null && _next == null && _timing.CurTime >= _notBefore)
            Renew(number: _cfg.GetCVar(WGDenCVars.HubNumber));
        if (HubMap != null)
            WakeOldHubs();

        // What only makes sense here, such as some recipes, asks for this.
        var visitors = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (visitors.MoveNext(out var uid, out _, out var xform))
        {
            if (HasComp<WGShardComponent>(xform.MapUid))
                EnsureComp<WGDenVisitorComponent>(uid);
        }
    }

    /// <summary>Hubs of a server that is no more: bare maps with the people on them who were there at the end.</summary>
    private void WakeOldHubs()
    {
        foreach (var old in _shards.Shards.Where(IsOldHub).ToList())
        {
            if (old is { State: WGShardState.Stored, Fault: null })
                _shards.Wake(old);
            else if (old is { State: WGShardState.Awake, Goal: not WGShardGoal.Gone })
                Leave(old);
        }
    }

    /// <summary>Everybody moves from an old hub to the one there is, and the old one goes.</summary>
    private void Leave(WGShard old)
    {
        BringOver(old);
        _shards.Delete(old);
    }

    private bool IsKnown(WGShard shard) => _shards.TryGetShard(shard.Id, out var known) && known == shard;

    private bool IsOldHub(WGShard shard) => shard.Kind == HubKind && shard != _hub && shard != _next;

    /// <summary>
    /// Whoever was in the last hub is put into this one, so there has to be one first. If that one could not be loaded, it is
    /// tried once more for each who comes back, and then they are told like with any other zone.
    /// </summary>
    private void OnReturnAttempt(ref WGShardReturnAttemptEvent args)
    {
        if (_enabled && IsOldHub(args.Shard) && (args.Shard.Fault == null || HubMap == null))
            args.NotYet = true;
    }

    /// <summary>
    /// Builds a hub. The one there is stays until it is done; then everybody in it finds themselves in the new one. False
    /// if one is being built already, or that form can't be.
    /// </summary>
    /// <param name="form">Null leaves it to the settings and the number, as for <paramref name="folk"/>.</param>
    /// <param name="number">0 for a new one.</param>
    public bool Renew(ProtoId<WGHubFormPrototype>? form = null, WGHubFolk? folk = null, int number = 0)
    {
        if (!_enabled || _next != null || !_shards.Ready || !_shards.Listed)
            return false;
        if (form is { } wanted && Buildable().All(one => one.ID != wanted.Id))
            return false;

        if (number == 0)
            number = _random.Next(1, int.MaxValue);
        _nextIs = default;
        _nextIs = Describe(number, form, folk);
        _next = _shards.Create(HubKind, number);
        Log.Info($"Building a hub: {_nextIs.Form}, {_nextIs.Folk}, number {number} of season {_nextIs.Season}.");
        return true;
    }

    /// <summary>
    /// What the hub of a number is. The same number gives the same hub as long as the season, the forms and the settings
    /// that fix its form or its people stay.
    /// </summary>
    /// <param name="form">Null leaves it to the settings and the number, as for <paramref name="folk"/>. Nobody lives in a form that is deserted.</param>
    public WGDenHub Describe(int number, ProtoId<WGHubFormPrototype>? form = null, WGHubFolk? folk = null)
    {
        if (_nextIs.Number == number && form == null && folk == null)
            return _nextIs;

        // Not the numbers the planner begins with, or the streets would go with the form.
        var random = new Random(number ^ 0x5745);
        var forms = Buildable().ToList();
        var left = random.NextSingle() * forms.Sum(one => one.Weight);
        var rolled = forms.FirstOrDefault(one => (left -= one.Weight) <= 0) ?? forms[^1];
        left = random.NextSingle() * Crowds.Sum(one => one.Weight);
        var crowd = Crowds.FirstOrDefault(one => (left -= one.Weight) <= 0).Folk;

        if (_cfg.GetCVar(WGDenCVars.HubForm) is { Length: > 0 } named)
        {
            if (forms.Find(one => one.ID == named) is { } wanted)
                rolled = wanted;
            else
                Log.Error($"{WGDenCVars.HubForm.Name} is {named}, which is no form of a hub that can be built.");
        }

        if (_cfg.GetCVar(WGDenCVars.HubFolk) is { Length: > 0 } who)
        {
            if (TryParseFolk(who, out var wanted))
                crowd = wanted;
            else
                Log.Error($"{WGDenCVars.HubFolk.Name} is {who}, which is none of {string.Join(", ", Enum.GetNames<WGHubFolk>())}.");
        }

        if (form is { } asked)
            rolled = _proto.Index(asked);
        return new WGDenHub(_cfg.GetCVar(WGDenCVars.Season), number, rolled.ID, rolled.Deserted ? WGHubFolk.PlayersOnly : folk ?? crowd);
    }

    public static bool TryParseFolk(string text, out WGHubFolk folk)
    {
        return Enum.TryParse(text, true, out folk) && Enum.IsDefined(folk);
    }

    /// <summary>
    /// The forms there is everything for: a site for each kind of thing that stands about in them, or a look for their
    /// streets and a building or a site for each use of their lots.
    /// </summary>
    public IEnumerable<WGHubFormPrototype> Buildable()
    {
        var kinds = _proto.EnumeratePrototypes<WGDenSitePrototype>().Select(site => site.Kind).ToHashSet();
        var looks = _proto.EnumeratePrototypes<WGDenLookPrototype>().Select(look => look.Form.Id).ToHashSet();
        return _proto.EnumeratePrototypes<WGHubFormPrototype>()
            .Where(form => form.Things.All(thing => kinds.Contains(thing.Kind))
                           && (form.Lots.Count == 0
                               ? form.Things.Count > 0
                               : looks.Contains(form.ID) && form.Uses.Keys.All(use => WGHubBuilder.HasBuilding(use) || kinds.Contains($"{use}"))))
            .OrderBy(form => form.ID, StringComparer.Ordinal);
    }

    /// <summary>Takes somebody from another zone to the hub, with what they pull. False if that can't be done now.</summary>
    public bool LeadToHub(EntityUid who)
    {
        return _hub is { } hub && HubMap is { } map && ArrivalIn(map) is { } place && _shards.Cross(who, hub, place);
    }

    /// <summary>Puts somebody on the road around the stone. False while there is no hub.</summary>
    public bool Arrive(EntityUid who)
    {
        if (HubMap is not { } map || ArrivalIn(map) is not { } place)
            return false;

        _transform.SetCoordinates(who, place);
        return true;
    }

    /// <summary>A place on the road around the stone.</summary>
    internal EntityCoordinates? ArrivalIn(EntityUid map)
    {
        if (!TryComp<WGDenHubComponent>(map, out var hub))
            return null;

        var tile = hub.Arrivals.Count > 0 ? _random.Pick(hub.Arrivals) : Vector2i.Zero;
        return new EntityCoordinates(map, tile + new Vector2(0.5f, 0.5f));
    }

    private void OnShard(ref WGShardStateChangedEvent args)
    {
        switch (args.Shard.State)
        {
            case WGShardState.Awake when args.Shard == _next:
                var old = _hub;
                _hub = _next;
                _next = null;
                if (old != null)
                {
                    BringOver(old);
                    _shards.Delete(old);
                }

                TakeOver(args.Shard.Map!.Value);
                var ev = new WGDenHubReadyEvent(args.Shard.Map!.Value, _nextIs);
                RaiseLocalEvent(ref ev);
                break;
            case WGShardState.Awake when _enabled && IsOldHub(args.Shard) && HubMap != null:
                Leave(args.Shard);
                break;
            case WGShardState.Gone when args.Shard == _next:
                if (args.Shard.Fault is { } fault)
                {
                    Log.Error($"A hub could not be built. The next is tried in {TryAgain.TotalSeconds:0} seconds: {fault}");
                    _notBefore = _timing.CurTime + TryAgain;
                }

                _next = null;
                break;

            // A new round begins, or somebody deleted its map.
            case WGShardState.Gone or WGShardState.Stored when args.Shard == _hub:
                _hub = null;
                break;
        }
    }

    /// <summary>What somebody is in or on, as far up as it goes.</summary>
    private EntityUid Top(EntityUid uid, EntityUid map)
    {
        while (Transform(uid).ParentUid is var parent && parent != map && parent.IsValid())
        {
            uid = parent;
        }

        return uid;
    }

    /// <summary>Takes everybody out of an old hub, also those who sleep there, along with what they sit in.</summary>
    private void BringOver(WGShard old)
    {
        if (old.Map is not { } map)
            return;

        // Unlike at a gate, also with the chair they sit in.
        foreach (var uid in _shards.PeopleIn(map).Select(uid => Top(uid, map)).ToHashSet())
        {
            Arrive(uid);
        }

        // Ghosts are nobody's body, but they want to see what comes next.
        var ghosts = EntityQueryEnumerator<ActorComponent, TransformComponent>();
        while (ghosts.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == map)
                Arrive(uid);
        }
    }
}