using System.Linq;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server.Actions;
using Content.Server.Afk;
using Content.Server.EUI;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.RaceSkrell.Depth;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSkrell.Depth;

/// <summary>
/// Centuries Deep: the first time a Skrell lives through something worth remembering, a light shows around it and it gains an
/// insight. Every third one lets it deepen a power for the rest of the round.
/// </summary>
public sealed partial class WGSkrellDepthSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private IAfkManager _afk = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PlayTimeTrackingManager _playTime = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGSkrellMindSystem _minds = default!;

    /// <summary>Time played as a Skrell, kept with the hours of the jobs.</summary>
    public static readonly ProtoId<PlayTimeTrackerPrototype> Tracker = "WGSkrellLife";

    private const string DepthAction = "WGActionCenturiesDeep";
    private const string InsightLight = "WGSkrellInsightLight";
    private const string DeepeningLight = "WGSkrellDeepeningLight";

    /// <summary>The innermost band that is the Coda.</summary>
    private const int CodaBand = 4;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(5);

    private TimeSpan _nextLook;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellDepthComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGSkrellDepthComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSkrellDepthComponent, WGSkrellDepthActionEvent>(OnAction);
        _playTime.CalcTrackers += OnCalcTrackers;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _playTime.CalcTrackers -= OnCalcTrackers;
    }

    private void OnCalcTrackers(ICommonSession player, HashSet<string> trackers)
    {
        if (player.AttachedEntity is { } uid && HasComp<WGSkrellDepthComponent>(uid) && !_mobState.IsDead(uid) && !_afk.IsAfk(player))
            trackers.Add(Tracker);
    }

    private void OnMapInit(Entity<WGSkrellDepthComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Action = _actions.AddAction(ent, DepthAction);
    }

    private void OnShutdown(Entity<WGSkrellDepthComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.Action);
    }

    private void OnAction(Entity<WGSkrellDepthComponent> ent, ref WGSkrellDepthActionEvent args)
    {
        if (args.Handled || !TryComp<ActorComponent>(ent, out var actor))
            return;

        args.Handled = true;
        _eui.OpenEui(new WGSkrellDepthEui(this, ent), actor.PlayerSession);
    }

    #region Insights

    /// <summary>Counts something the Skrell lived through, the first time in a round. Nothing for anyone else.</summary>
    public void Gain(EntityUid uid, WGSkrellInsight insight)
    {
        if (TerminatingOrDeleted(uid) || !TryComp<WGSkrellDepthComponent>(uid, out var depth) || !depth.Insights.Add(insight))
            return;

        // Others see that something happened, and not what.
        SpawnAttachedTo(InsightLight, new EntityCoordinates(uid, default));
        _popup.PopupEntity(Loc.GetString("wg-centuries-insight-others", ("skrell", Identity.Entity(uid, EntityManager))), uid,
            Filter.PvsExcept(uid), true);
        _popup.PopupEntity(Loc.GetString($"wg-centuries-insight-{insight.ToString().ToLowerInvariant()}"), uid, uid, PopupType.Medium);
        if (depth.Insights.Count % depth.PerDeepening == 0)
            _popup.PopupEntity(Loc.GetString("wg-centuries-ready"), uid, uid, PopupType.Large);
    }

    /// <summary>Keeps someone in mind whom the Skrell held on to, until they stand again.</summary>
    public void Remember(EntityUid uid, EntityUid patient)
    {
        if (TryComp<WGSkrellDepthComponent>(uid, out var depth) && !depth.Insights.Contains(WGSkrellInsight.BroughtBack))
            depth.Patients.Add(patient);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        var skrell = new List<(EntityUid Uid, WGSkrellDepthComponent Depth, ICommonSession Session, TransformComponent Xform)>();
        var query = EntityQueryEnumerator<WGSkrellDepthComponent, ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var depth, out var actor, out var xform))
        {
            skrell.Add((uid, depth, actor.PlayerSession, xform));
        }

        foreach (var (uid, depth, session, xform) in skrell)
        {
            StartAhead(depth, session);
            Apply(uid, depth);
            if (HasComp<BiomeComponent>(xform.MapUid))
                Gain(uid, WGSkrellInsight.NewWorld);

            if (IsInCoda(uid, xform))
                Gain(uid, WGSkrellInsight.Coda);

            depth.Patients.RemoveWhere(patient => TerminatingOrDeleted(patient) || _mobState.IsDead(patient));
            if (depth.Patients.Any(patient => _minds.GetCut(patient) != WGMindCut.Out && _minds.IsUpright(patient) && !_minds.IsDown(patient)))
            {
                depth.Patients.Clear();
                Gain(uid, WGSkrellInsight.BroughtBack);
            }
        }
    }

    /// <summary>Whether someone is out in the Coda, aboard or adrift.</summary>
    public bool IsInCoda(EntityUid uid, TransformComponent? xform = null)
    {
        xform ??= Transform(uid);
        return (CompOrNull<WGDriftComponent>(xform.GridUid) ?? CompOrNull<WGDriftComponent>(uid))?.Band >= CodaBand;
    }

    /// <summary>A player who has lived as a Skrell for long starts with a deepening or two.</summary>
    private void StartAhead(WGSkrellDepthComponent depth, ICommonSession session)
    {
        if (depth.HeadStart < depth.HeadStarts.Count && _playTime.TryGetTrackerTime(session, Tracker, out var time))
            depth.HeadStart = Math.Max(depth.HeadStart, depth.HeadStarts.Count(hours => time.Value >= hours));
    }

    #endregion

    #region Deepening

    /// <summary>How many powers can still be deepened now.</summary>
    public int GetOpen(WGSkrellDepthComponent depth)
    {
        return depth.HeadStart + depth.Insights.Count / depth.PerDeepening - depth.Chosen.Count;
    }

    /// <summary>Every way this Skrell could deepen a power, by an id the window sends back.</summary>
    private Dictionary<string, WGSkrellDeepened> GetOffers(EntityUid uid, WGSkrellDepthComponent depth)
    {
        var offers = new Dictionary<string, WGSkrellDeepened>();
        foreach (var power in Enum.GetValues<WGSkrellPower>())
        {
            if (_minds.GetNumbers(uid, power) is not { } numbers || depth.Chosen.Count(chosen => chosen.Power == power) >= depth.MostPerPower)
                continue;

            foreach (var kind in numbers.Deepens)
            {
                offers[$"{power}-{kind}"] = new WGSkrellDeepened { Power = power, Kind = kind };
            }
        }

        return offers;
    }

    /// <summary>Deepens a power for the rest of the round, if there is one to deepen.</summary>
    public bool TryDeepen(EntityUid uid, string id)
    {
        if (!TryComp<WGSkrellDepthComponent>(uid, out var depth) || GetOpen(depth) <= 0 || _minds.GetCut(uid) == WGMindCut.Out
            || !GetOffers(uid, depth).TryGetValue(id, out var chosen))
            return false;

        Apply(uid, depth);
        depth.Chosen.Add(chosen);
        Apply(uid, depth);
        SpawnAttachedTo(DeepeningLight, new EntityCoordinates(uid, default));
        _popup.PopupEntity(Loc.GetString("wg-centuries-deepened-others", ("skrell", Identity.Entity(uid, EntityManager))), uid,
            Filter.PvsExcept(uid), true, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-centuries-deepened"), uid, uid, PopupType.Medium);
        return true;
    }

    /// <summary>Writes the choices that aren't in this body's numbers yet, as in a new clone.</summary>
    private void Apply(EntityUid uid, WGSkrellDepthComponent depth)
    {
        for (; depth.Applied < depth.Chosen.Count; depth.Applied++)
        {
            var chosen = depth.Chosen[depth.Applied];
            _minds.Deepen(uid, chosen.Power, chosen.Kind);
        }
    }

    /// <summary>What the window shows.</summary>
    public WGSkrellDepthEuiState GetState(EntityUid uid)
    {
        if (!TryComp<WGSkrellDepthComponent>(uid, out var depth))
            return new WGSkrellDepthEuiState(new List<string>(), 0, 0, new List<WGSkrellDepthOffer>());

        var insights = depth.Insights.Order().Select(insight => Loc.GetString($"wg-centuries-insight-{insight.ToString().ToLowerInvariant()}")).ToList();
        var offers = GetOffers(uid, depth).Select(offer => new WGSkrellDepthOffer(offer.Key, Loc.GetString("wg-centuries-offer",
            ("power", Loc.GetString($"wg-centuries-power-{offer.Value.Power.ToString().ToLowerInvariant()}")),
            ("change", Loc.GetString($"wg-centuries-change-{offer.Value.Kind.ToString().ToLowerInvariant()}"))))).ToList();
        return new WGSkrellDepthEuiState(insights, GetOpen(depth), depth.PerDeepening - depth.Insights.Count % depth.PerDeepening, offers);
    }

    #endregion
}
