using Content.Server._WG.InnateOrgans;
using Content.Server._WG.Scents;
using Content.Shared._Common.Consent;
using Content.Shared._WG.Genitals.Components;
using Content.Shared._WG.Genitals.Systems;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Intimacy;
using Content.Shared._WG.Scents;
using Content.Shared.Actions;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Intimacy;

/// <summary>
/// Pheromones let out with an action. They only reach players who turned on Pheromones, and nobody else is told of them.
/// </summary>
public sealed partial class PheromoneSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private GenitalConsentSystem _consent = default!;
    [Dependency] private IGameTiming _time = default!;
    [Dependency] private IntimacySystem _sessions = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedArousalSystem _arousal = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGBodyScentSystem _scents = default!;
    [Dependency] private WingedFlightSystem _suits = default!;

    public static readonly ProtoId<ConsentTogglePrototype> Toggle = "WGPheromones";
    private static readonly ProtoId<WGScentNotePrototype> Musk = "WGScentMusk";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPheromoneGlandComponent, InnateOrganWorkingEvent>(OnWorking);
        SubscribeLocalEvent<WGPheromoneGlandComponent, WGReleasePheromonesActionEvent>(OnRelease);
    }

    private void OnWorking(Entity<WGPheromoneGlandComponent> ent, ref InnateOrganWorkingEvent args)
    {
        ent.Comp.Until = null;
        if (args.Working)
        {
            _actions.AddAction(args.Body, ref ent.Comp.ActionEntity, ent.Comp.Action, ent);
            return;
        }

        QueueDel(ent.Comp.ActionEntity);
        ent.Comp.ActionEntity = null;
    }

    private void OnRelease(Entity<WGPheromoneGlandComponent> ent, ref WGReleasePheromonesActionEvent args)
    {
        if (args.Handled)
            return;

        var body = args.Performer;
        var optedIn = _sessions.OptedIn(body);
        if (!optedIn || _suits.InHardsuit(body))
        {
            _popup.PopupEntity(Loc.GetString(optedIn ? "wg-pheromones-suit" : "wg-adult-organ-off"), body, body);
            return;
        }

        args.Handled = true;
        ent.Comp.Until = _time.CurTime + ent.Comp.Duration;
        ent.Comp.NextPulse = _time.CurTime;
        ent.Comp.Noticed.Clear();
        _scents.Add(body, Musk, 1f);
        _popup.PopupEntity(Loc.GetString("wg-pheromones-released"), body, body);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _time.CurTime;
        var query = EntityQueryEnumerator<WGPheromoneGlandComponent, WGInnateOrganComponent>();
        while (query.MoveNext(out _, out var gland, out var organ))
        {
            if (gland.Until is not { } until || now < gland.NextPulse)
                continue;

            if (now >= until || organ.WorksIn is not { } body || !_sessions.OptedIn(body))
            {
                gland.Until = null;
                continue;
            }

            gland.NextPulse = now + gland.Interval;
            if (!_suits.InHardsuit(body))
                Pulse(body, gland);
        }
    }

    private void Pulse(EntityUid body, WGPheromoneGlandComponent gland)
    {
        foreach (var (uid, anatomy) in _lookup.GetEntitiesInRange<GenitalsComponent>(Transform(body).Coordinates, gland.Range))
        {
            if (uid == body || anatomy.Arousal >= gland.Limit || !Smells(uid, body, gland.Range))
                continue;

            var gain = Math.Min(gland.Gain, gland.Limit - anatomy.Arousal);
            if (_arousal.TryAdjustArousal((uid, anatomy), gain, Toggle, body) && gland.Noticed.Add(uid))
                _popup.PopupEntity(Loc.GetString("wg-pheromones-noticed", ("user", body)), body, uid);
        }
    }

    /// <summary>Whether a scent reaches somebody: they opted in, didn't block its source and can smell it.</summary>
    public bool Smells(EntityUid uid, EntityUid source, float range)
    {
        return _sessions.Eligible(uid)
            && _consent.HasStrictConsent(uid, Toggle)
            && !_sessions.Recovering(uid)
            && _sessions.MayAffect(source, uid, range)
            && _scents.CanSmell(uid, source, out _);
    }
}
