using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Actions;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Breath;
using Content.Shared._WG.RMCCore.Tackle;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Actions.Events;
using Content.Shared.CombatMode;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.StatusEffect;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.Breath;

/// <summary>
/// Sitting still: a breath for every eight seconds of it, and calm for whoever stays beside them. Any hit, shove, step or
/// change of mood ends it.
/// </summary>
public sealed partial class WGSittingStillSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private WGAlcoholSystem _alcohol = default!;
    [Dependency] private WGMealSystem _meals = default!;
    [Dependency] private WGMeleeCombatSystem _melee = default!;
    [Dependency] private WGOniBreathSystem _breath = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;

    /// <summary>How far someone can be nudged before it counts as a step, in tiles.</summary>
    private const float Nudge = 0.3f;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    private static readonly string[] Shaking = { "Jitter", "Stutter" };

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniBreathComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGOniBreathComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGOniBreathComponent, WGSitStillActionEvent>(OnAction);
        SubscribeLocalEvent<WGOniBreathComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGOniBreathComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGSittingStillComponent, MoveInputEvent>(OnMoveInput);
        SubscribeLocalEvent<WGSittingStillComponent, WolfmedBodyHitEvent>(OnHit);
        SubscribeLocalEvent<WGSittingStillComponent, WGMeleeLandedEvent>(OnBlow);
        SubscribeLocalEvent<WGSittingStillComponent, DisarmAttemptEvent>(OnShoved);
        SubscribeLocalEvent<WGSittingStillComponent, CMDisarmEvent>(OnTackled);
        SubscribeLocalEvent<WGSittingStillComponent, PlayerDetachedEvent>(OnDetached);
    }

    private void OnMapInit(Entity<WGOniBreathComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.SitActionEntity, ent.Comp.SitAction);
        _actions.AddAction(ent, ref ent.Comp.ReleaseActionEntity, ent.Comp.ReleaseAction);
        _actions.AddAction(ent, ref ent.Comp.ClapActionEntity, ent.Comp.ClapAction);
    }

    private void OnShutdown(Entity<WGOniBreathComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.SitActionEntity);
        _actions.RemoveAction(ent, ent.Comp.ReleaseActionEntity);
        _actions.RemoveAction(ent, ent.Comp.ClapActionEntity);
        if (!TerminatingOrDeleted(ent))
            RemComp<WGSittingStillComponent>(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _next)
            return;

        _next = now + Interval;
        var breaths = EntityQueryEnumerator<WGOniBreathComponent>();
        while (breaths.MoveNext(out var uid, out var breath))
        {
            if (breath.Count == 0 || now < breath.FadesAt && !_mobState.IsDead(uid))
                continue;

            _breath.Clear((uid, breath));
            _popup.PopupEntity(Loc.GetString("wg-oni-breath-faded"), uid, uid);
        }

        var sitting = EntityQueryEnumerator<WGSittingStillComponent, WGOniBreathComponent>();
        while (sitting.MoveNext(out var uid, out var comp, out var breath))
        {
            if (!CanSit(uid) || _combat.IsInCombatMode(uid) || HasMoved(uid, comp))
            {
                Disturb(uid);
                continue;
            }

            if (now >= comp.NextBreath)
            {
                comp.NextBreath = now + breath.GatherTime;
                // Drink clouds it. They can sit all the same.
                if (_alcohol.DrunkPhase(uid) == WGDrugPhase.None && _breath.TryGather((uid, breath)))
                    _popup.PopupEntity(Loc.GetString("wg-oni-breath-gathered", ("count", breath.Count)), uid, uid);
            }

            KeepCompany((uid, comp), breath, now);
        }
    }

    #region Sitting

    private void OnAction(Entity<WGOniBreathComponent> ent, ref WGSitStillActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (HasComp<WGSittingStillComponent>(ent))
            GetUp(ent);
        else
            TrySit(ent);
    }

    /// <summary>Sits someone down where they are, or says why not.</summary>
    public bool TrySit(Entity<WGOniBreathComponent> ent)
    {
        if (HasComp<WGSittingStillComponent>(ent) || !CanSit(ent) || !_strength.CanKeep(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-breath-no-sit"), ent, ent);
            return false;
        }

        _combat.SetInCombatMode(ent, false);
        _melee.LowerGuard(ent);
        var sitting = AddComp<WGSittingStillComponent>(ent);
        sitting.Spot = _transform.GetMoverCoordinates(ent);
        sitting.NextBreath = _timing.CurTime + ent.Comp.GatherTime;
        _actions.SetToggled(ent.Comp.SitActionEntity, true);
        _popup.PopupEntity(Loc.GetString("wg-oni-breath-sit", ("user", Identity.Entity(ent, EntityManager))), ent);
        if (_alcohol.DrunkPhase(ent) != WGDrugPhase.None)
            _popup.PopupEntity(Loc.GetString("wg-oni-breath-drunk"), ent, ent, PopupType.SmallCaution);

        return true;
    }

    /// <summary>Whether someone is awake, on their feet or their seat, and in nobody's arms.</summary>
    private bool CanSit(EntityUid uid)
    {
        return _mobState.IsAlive(uid) && !_strength.IsCarriedOrPulled(uid) && !_containers.IsEntityInContainer(uid)
               && !_strength.IsDown(uid);
    }

    private bool HasMoved(EntityUid uid, WGSittingStillComponent comp)
    {
        if (!comp.Spot.IsValid(EntityManager))
            return true;

        var here = _transform.GetMapCoordinates(uid);
        var spot = _transform.ToMapCoordinates(comp.Spot);
        return here.MapId != spot.MapId || (here.Position - spot.Position).Length() > Nudge;
    }

    /// <summary>Gets someone up. The breath they were on is lost, those they have stay.</summary>
    public void GetUp(EntityUid uid)
    {
        if (!RemComp<WGSittingStillComponent>(uid))
            return;

        if (TryComp<WGOniBreathComponent>(uid, out var breath))
            _actions.SetToggled(breath.SitActionEntity, false);
    }

    private void Disturb(EntityUid uid)
    {
        if (!HasComp<WGSittingStillComponent>(uid))
            return;

        GetUp(uid);
        _popup.PopupEntity(Loc.GetString("wg-oni-breath-disturbed"), uid, uid, PopupType.SmallCaution);
    }

    private void OnMoveInput(Entity<WGSittingStillComponent> ent, ref MoveInputEvent args)
    {
        if (args.HasDirectionalMovement)
            GetUp(ent);
    }

    private void OnHit(Entity<WGSittingStillComponent> ent, ref WolfmedBodyHitEvent args) => Disturb(ent);

    private void OnBlow(Entity<WGSittingStillComponent> ent, ref WGMeleeLandedEvent args) => Disturb(ent);

    private void OnShoved(Entity<WGSittingStillComponent> ent, ref DisarmAttemptEvent args) => Disturb(ent);

    private void OnTackled(Entity<WGSittingStillComponent> ent, ref CMDisarmEvent args) => Disturb(ent);

    private void OnDetached(Entity<WGSittingStillComponent> ent, ref PlayerDetachedEvent args) => GetUp(ent);

    private void OnExamined(Entity<WGOniBreathComponent> ent, ref ExaminedEvent args)
    {
        if (HasComp<WGSittingStillComponent>(ent))
            args.PushMarkup(Loc.GetString("wg-oni-breath-examine-sitting", ("user", Identity.Entity(ent, EntityManager))));

        if (ent.Comp.Count > 0)
            args.PushMarkup(Loc.GetString("wg-oni-breath-examine", ("user", Identity.Entity(ent, EntityManager)), ("count", ent.Comp.Count)));
    }

    private void OnRejuvenate(Entity<WGOniBreathComponent> ent, ref RejuvenateEvent args)
    {
        _breath.EndWait(ent);
        ent.Comp.Calmed.Clear();
    }

    #endregion

    #region Company

    /// <summary>Whoever stays put and peaceful beside them for a minute stops shaking and stuttering, and is the better for it.</summary>
    private void KeepCompany(Entity<WGSittingStillComponent> ent, WGOniBreathComponent breath, TimeSpan now)
    {
        var near = _lookup.GetEntitiesInRange<HumanoidAppearanceComponent>(Transform(ent).Coordinates, breath.CompanyRange);
        foreach (var gone in ent.Comp.Company.Keys.Where(uid => near.All(other => other.Owner != uid)).ToArray())
        {
            ent.Comp.Company.Remove(gone);
        }

        foreach (var (uid, until) in breath.Calmed)
        {
            if (now >= until)
                breath.Calmed.Remove(uid);
        }

        foreach (var other in near)
        {
            if (other.Owner == ent.Owner || !_mobState.IsAlive(other) || _combat.IsInCombatMode(other) || breath.Calmed.ContainsKey(other))
            {
                ent.Comp.Company.Remove(other);
                continue;
            }

            // Relative to the one they sit with, so a ship under way doesn't count as fidgeting.
            var spot = _transform.GetWorldPosition(other) - _transform.GetWorldPosition(ent);
            if (!ent.Comp.Company.TryGetValue(other, out var stay) || (stay.Spot - spot).Length() > Nudge)
            {
                ent.Comp.Company[other] = (now, spot);
                continue;
            }

            if (now - stay.Since < breath.CompanyTime)
                continue;

            ent.Comp.Company.Remove(other);
            breath.Calmed[other] = now + breath.CompanyWait;
            foreach (var effect in Shaking)
            {
                _status.TryRemoveStatusEffect(other, effect);
            }

            _meals.AddComfort(other, breath.CompanyComfort);
            _popup.PopupEntity(Loc.GetString("wg-oni-breath-company", ("user", Identity.Entity(ent, EntityManager))), other, other, PopupType.Medium);
        }
    }

    #endregion
}
