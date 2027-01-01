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

    private static readonly ProtoId<WGShardKindPrototype> HubKind = "WGShardDenHub";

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

    /// <summary>What the hub there is now was made of.</summary>
    public WGDenHub? Hub => CompOrNull<WGDenHubComponent>(HubMap)?.Hub;

    /// <summary>What the hub that is being built will be.</summary>
    public WGDenHub? Building => _next != null ? _nextIs : null;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, WGDenCVars.Enabled, value => _enabled = value, true);
        SubscribeLocalEvent<WGShardStateChangedEvent>(OnShard);
        InitializeStone();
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
        if (_hub == null && _next == null && _timing.CurTime >= _notBefore)
            Renew(number: _cfg.GetCVar(WGDenCVars.HubNumber));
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
        var rolled = Describe(number);
        _nextIs = rolled with { Form = form ?? rolled.Form, Folk = folk ?? rolled.Folk };
        _next = _shards.Create(HubKind, number);
        Log.Info($"Building a hub: {_nextIs.Form}, {_nextIs.Folk}, number {number} of season {_nextIs.Season}.");
        return true;
    }

    /// <summary>
    /// What the hub of a number is. The same number gives the same hub as long as the season, the forms and the settings
    /// that fix its form or its people stay.
    /// </summary>
    public WGDenHub Describe(int number)
    {
        if (_nextIs.Number == number)
            return _nextIs;

        // Not the numbers the planner begins with, or the streets would go with the form.
        var random = new Random(number ^ 0x5745);
        var forms = Buildable().ToList();
        var left = random.NextSingle() * forms.Sum(form => form.Weight);
        var rolled = forms.FirstOrDefault(form => (left -= form.Weight) <= 0) ?? forms[^1];
        left = random.NextSingle() * Crowds.Sum(crowd => crowd.Weight);
        var folk = Crowds.FirstOrDefault(crowd => (left -= crowd.Weight) <= 0).Folk;

        if (_cfg.GetCVar(WGDenCVars.HubForm) is { Length: > 0 } named)
        {
            if (forms.Find(form => form.ID == named) is { } wanted)
                rolled = wanted;
            else
                Log.Error($"{WGDenCVars.HubForm.Name} is {named}, which is no form of a hub that can be built.");
        }

        if (_cfg.GetCVar(WGDenCVars.HubFolk) is { Length: > 0 } who)
        {
            if (TryParseFolk(who, out var wanted))
                folk = wanted;
            else
                Log.Error($"{WGDenCVars.HubFolk.Name} is {who}, which is none of {string.Join(", ", Enum.GetNames<WGHubFolk>())}.");
        }

        return new WGDenHub(_cfg.GetCVar(WGDenCVars.Season), number, rolled.ID, rolled.Deserted ? WGHubFolk.PlayersOnly : folk);
    }

    public static bool TryParseFolk(string text, out WGHubFolk folk)
    {
        return Enum.TryParse(text, true, out folk) && Enum.IsDefined(folk);
    }

    /// <summary>The forms there is everything for: a site for each kind of thing that stands about in them.</summary>
    public IEnumerable<WGHubFormPrototype> Buildable()
    {
        var kinds = _proto.EnumeratePrototypes<WGDenSitePrototype>().Select(site => site.Kind).ToHashSet();
        return _proto.EnumeratePrototypes<WGHubFormPrototype>()
            .Where(form => form.Things.Count > 0 && form.Lots.Count == 0 && form.Things.All(thing => kinds.Contains(thing.Kind)))
            .OrderBy(form => form.ID, StringComparer.Ordinal);
    }

    /// <summary>Puts somebody on the road around the stone. False while there is no hub.</summary>
    public bool Arrive(EntityUid who)
    {
        if (HubMap is not { } map || !TryComp<WGDenHubComponent>(map, out var hub))
            return false;

        var tile = hub.Arrivals.Count > 0 ? _random.Pick(hub.Arrivals) : Vector2i.Zero;
        _transform.SetCoordinates(who, new EntityCoordinates(map, tile + new Vector2(0.5f, 0.5f)));
        return true;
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
            case WGShardState.Gone when args.Shard == _next:
                Log.Error($"A hub could not be built. The next is tried in {TryAgain.TotalSeconds:0} seconds: {args.Shard.Fault}");
                _notBefore = _timing.CurTime + TryAgain;
                _next = null;
                break;
            case WGShardState.Gone when args.Shard == _hub:
                _hub = null;
                break;
        }
    }

    /// <summary>Takes everybody out of an old hub, also those whose players have left, along with what they sit in.</summary>
    private void BringOver(WGShard old)
    {
        if (old.Map is not { } map)
            return;

        var moving = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<MindContainerComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mind, out var xform))
        {
            if (xform.MapUid != map || uid == map || !mind.HasMind && !HasComp<ActorComponent>(uid))
                continue;

            var top = uid;
            while (Transform(top).ParentUid is var parent && parent != map && parent.IsValid())
            {
                top = parent;
            }

            moving.Add(top);
        }

        foreach (var uid in moving)
        {
            Arrive(uid);
        }
    }
}