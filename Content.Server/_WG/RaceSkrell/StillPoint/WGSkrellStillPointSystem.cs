using Content.Server._WG.Lattice;
using Content.Server._WG.RaceSkrell.Depth;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Shared._WG.Lattice;
using Content.Shared._WG.RaceSkrell.StillPoint;
using Content.Shared.Alert;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSkrell.StillPoint;

/// <summary>
/// The Still Point: a Skrell that sits still keeps half the Drift off everyone near. What it keeps off others gathers in its
/// own head. The ship's Drift, its rot and what hunts in the Coda don't care.
/// </summary>
public sealed partial class WGSkrellStillPointSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGDriftMindSystem _drift = default!;
    [Dependency] private WGSkrellDepthSystem _depth = default!;
    [Dependency] private WGSkrellMindSystem _minds = default!;

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    /// <summary>How long the calm outlasts the last look, so that it has no gaps.</summary>
    private static readonly TimeSpan Slack = TimeSpan.FromSeconds(1.5);

    /// <summary>Lies on the floor round the Skrell while it holds, so that everyone sees where the calm comes from.</summary>
    private const string Ring = "WGSkrellStillRing";

    /// <summary>How far the Skrell can shift and still sit, in tiles.</summary>
    private const float Shift = 0.3f;

    private readonly HashSet<Entity<ActorComponent>> _near = new();
    private readonly List<Entity<WGSkrellHoldingStillComponent>> _holding = new();
    private TimeSpan _nextLook;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellStillPointComponent, WGSkrellStillPointActionEvent>(OnAction);
        SubscribeLocalEvent<WGSkrellHoldingStillComponent, WGLeaveStillPointAlertEvent>(OnLeave);
        SubscribeLocalEvent<WGSkrellHoldingStillComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnAction(Entity<WGSkrellStillPointComponent> ent, ref WGSkrellStillPointActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (HasComp<WGSkrellHoldingStillComponent>(ent))
            End(ent, "wg-still-point-end");
        else
            TryHold(ent);
    }

    /// <summary>Sits down and begins to hold it, or tells the Skrell why not.</summary>
    public bool TryHold(Entity<WGSkrellStillPointComponent> ent)
    {
        string? reason = null;
        if (!_minds.CanUse(ent.Owner, WGSkrellPower.StillPoint, out _, out var refused))
            reason = refused;
        else if (OwnDrift(ent) > ent.Comp.TooMuch)
            reason = Loc.GetString("wg-still-point-too-much");

        if (reason != null)
        {
            _popup.PopupEntity(reason, ent, ent);
            return false;
        }

        var still = EnsureComp<WGSkrellHoldingStillComponent>(ent);
        still.At = Transform(ent).Coordinates;
        still.Ring = SpawnAttachedTo(Ring, new EntityCoordinates(ent, default));
        _alerts.ShowAlert(ent, ent.Comp.Alert);
        _popup.PopupEntity(Loc.GetString("wg-still-point-start"), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-still-point-start-others", ("skrell", Identity.Entity(ent, EntityManager))), ent,
            Filter.PvsExcept(ent), true);
        Calm(ent, _timing.CurTime);
        return true;
    }

    private void OnLeave(Entity<WGSkrellHoldingStillComponent> ent, ref WGLeaveStillPointAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        End(ent, "wg-still-point-end");
    }

    private void End(EntityUid uid, string line)
    {
        if (RemComp<WGSkrellHoldingStillComponent>(uid))
            _popup.PopupEntity(Loc.GetString(line), uid, uid);
    }

    private void OnShutdown(Entity<WGSkrellHoldingStillComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent.Comp.Ring))
            QueueDel(ent.Comp.Ring);

        if (!TerminatingOrDeleted(ent) && TryComp<WGSkrellStillPointComponent>(ent, out var gift))
            _alerts.ClearAlert(ent, gift.Alert);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        _holding.Clear();
        var query = EntityQueryEnumerator<WGSkrellHoldingStillComponent>();
        while (query.MoveNext(out var uid, out var holding))
        {
            _holding.Add((uid, holding));
        }

        foreach (var ent in _holding)
        {
            if (!TryComp<WGSkrellStillPointComponent>(ent, out var gift))
                RemComp<WGSkrellHoldingStillComponent>(ent);
            else if (_minds.GetCut(ent) != null || _minds.IsDown(ent)
                     || !_transform.InRange(Transform(ent).Coordinates, ent.Comp.At, Shift))
                End(ent, "wg-still-point-broken");
            else if (OwnDrift(ent) > gift.TooMuch)
                End(ent, "wg-still-point-too-much");
            else if (!_minds.PayToHold(ent.Owner, WGSkrellPower.StillPoint, LookEvery))
                End(ent, "wg-still-point-dry");
            else if (Calm((ent, gift), now))
            {
                _drift.Add(ent, gift.OwnDrift * (float) LookEvery.TotalMinutes, WGDriftFlavour.Unmooring, gift.OwnDriftMax);
                _depth.Gain(ent, WGSkrellInsight.StillPoint);
            }
        }
    }

    /// <summary>Calms everyone near for the next moment. True if someone besides the Skrell had any Drift to keep off.</summary>
    private bool Calm(Entity<WGSkrellStillPointComponent> ent, TimeSpan now)
    {
        if (_minds.GetNumbers(ent.Owner, WGSkrellPower.StillPoint) is not { } numbers)
            return false;

        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, numbers.Reach, _near);
        var kept = false;
        foreach (var person in _near)
        {
            if (!HasComp<MobStateComponent>(person) || !_drift.CanDrift(person))
                continue;

            var fresh = !TryComp<WGDriftCalmedComponent>(person, out var calmed);
            calmed ??= AddComp<WGDriftCalmedComponent>(person);
            // Two of them don't add up.
            calmed.Share = calmed.Until > now ? Math.Max(calmed.Share, ent.Comp.Share) : ent.Comp.Share;
            calmed.Until = now + LookEvery + Slack;

            if (person.Owner == ent.Owner || !TryComp<WGDriftComponent>(person, out var drift) || Math.Max(drift.Felt, drift.Mind) <= 0f)
                continue;

            kept = true;
            if (fresh)
                _popup.PopupEntity(Loc.GetString("wg-still-point-calm"), person, person);
        }

        return kept;
    }

    private float OwnDrift(EntityUid uid)
    {
        return CompOrNull<WGDriftComponent>(uid)?.Mind ?? 0f;
    }
}
