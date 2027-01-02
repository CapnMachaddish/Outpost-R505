using System.Linq;
using Content.Server._WG.Crossing;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server.EUI;
using Content.Shared._WG.Shards;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden.Landings;

/// <summary>
/// Some arches in the wild lead to Wolfgate, to the planet the wild is part of. Whoever walks into one is asked. While there is no
/// room on Wolfgate, and for whoever says no, it leads into the wild like any other.
/// </summary>
public sealed partial class WGDenAwaySystem : EntitySystem
{
    [Dependency] private EuiManager _euis = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGCrossingSystem _crossing = default!;

    /// <summary>How many of the arches on a planet that Wolfgate has lead there.</summary>
    public const float Share = 0.15f;

    /// <summary>How far somebody may have stepped back from the arch while they made up their mind, in tiles.</summary>
    private const float Near = 3f;

    /// <summary>The questions that are open.</summary>
    private readonly Dictionary<NetUserId, WGCrossingAskEui> _asked = new();

    /// <summary>Who has said no at which arch, or could not go.</summary>
    private readonly HashSet<(NetUserId, EntityUid)> _stay = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGGateLeadsEvent>(OnLeads);
        SubscribeLocalEvent<WGGateAwayEvent>(OnAway);
        SubscribeLocalEvent<WGGateComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            // To close one is a no, which goes on the list that is cleared next.
            _asked.Values.ToList().ForEach(question => question.Close());
            _asked.Clear();
            _stay.Clear();
        });
    }

    private void OnLeads(ref WGGateLeadsEvent args)
    {
        if (args.Marked || !TryComp<ActorComponent>(args.Who, out var actor) || _stay.Contains((actor.PlayerSession.UserId, args.Gate)))
            return;

        // Whoever is about to go isn't taken into the wild meanwhile.
        args.Away = (_crossing.IsLeaving(actor.PlayerSession.UserId) || _crossing.Open && _crossing.WhyNot(args.Who) == null)
                    && LandingBehind(args.From, args.Index) != null;
    }

    /// <summary>The planet on Wolfgate that an arch leads to, or null if it leads to none. It is the same each time.</summary>
    public WGDenLandingPrototype? LandingBehind(WGShard from, int index)
    {
        // Homes and landing zones have none.
        var kind = _proto.Index(from.Kind);
        if (kind.LastsHours == null || kind.Source is not WGShardPlanetSource source || CompOrNull<WGGatesComponent>(from.Map) is not { } gates
            || !LeadsAway(from.Seed, gates.Number, index))
            return null;

        var landings = _proto.EnumeratePrototypes<WGDenLandingPrototype>().ToList();
        return landings.Exists(one => one.Kind == from.Kind) ? null : landings.Find(one => _proto.Index(one.Planet).Ground == source.Planet);
    }

    /// <summary>Whether an arch is one of those, by the numbers of its zone.</summary>
    public static bool LeadsAway(int seed, int number, int index)
    {
        return new System.Random(unchecked(seed * 31 + number * 7919 + index * 104729)).NextSingle() < Share;
    }

    private void OnAway(ref WGGateAwayEvent args)
    {
        if (!TryComp<ActorComponent>(args.Who, out var actor) || LandingBehind(args.From, args.Index) is not { } landing || _asked.ContainsKey(actor.PlayerSession.UserId)
            || _crossing.IsLeaving(actor.PlayerSession.UserId))
            return;

        var (player, who, gate) = (actor.PlayerSession, args.Who, args.Gate);
        var question = _asked[player.UserId] = new WGCrossingAskEui(Loc.GetString("wg-den-away-title"), Loc.GetString("wg-den-away-text", ("planet", Loc.GetString(landing.Name))), Loc.GetString("wg-den-away-leave"), leave => Answer(player, who, gate, landing.Planet, leave));
        _euis.OpenEui(question, player);
    }

    /// <summary>What a player is being asked, for tests.</summary>
    internal WGCrossingAskEui? QuestionFor(NetUserId user) => _asked.GetValueOrDefault(user);

    private async void Answer(ICommonSession player, EntityUid who, EntityUid gate, string planet, bool leave)
    {
        _asked.Remove(player.UserId);
        if (TerminatingOrDeleted(gate) || TerminatingOrDeleted(who) || player.AttachedEntity != who)
            return;

        // Whoever has walked off has thought better of it.
        if (leave && _transform.InRange(Transform(who).Coordinates, Transform(gate).Coordinates, Near) && await _crossing.Leave(who, planet))
            return;

        _stay.Add((player.UserId, gate));
    }

    private void OnExamined(Entity<WGGateComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.State == WGGateState.Away)
            args.PushMarkup(Loc.GetString("wg-den-away-examine"));
    }
}
