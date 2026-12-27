using Content.Server._WG.WolfChem.Narcotics;
using Content.Shared._WG.RaceOni.Aim;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared._WG.RaceOni.SharedGourd;
using Content.Shared._WG.WolfChem.Narcotics;
using Content.Shared._WG.Wolfmed.Reagents;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceOni.SharedGourd;

/// <summary>
/// Follows how drunk an Oni is on sake from a gourd. Really drunk, they feel less pain, and pay for it in aim and breath.
/// Nothing here heals.
/// </summary>
public sealed partial class WGSakeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGAlcoholSystem _alcohol = default!;
    [Dependency] private WGHandSchoolsSystem _schools = default!;
    [Dependency] private WGOniAimSystem _aim = default!;
    [Dependency] private WolfmedPainReliefSystem _relief = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>How long one dose of relief lasts: a little past the next look.</summary>
    private static readonly TimeSpan DoseTime = TimeSpan.FromSeconds(3);

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSakeDrinkerComponent, WGGourdSakeEvent>(OnSake);
        SubscribeLocalEvent<WGSakeStateComponent, RejuvenateEvent>(OnRejuvenate);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var query = EntityQueryEnumerator<WGSakeStateComponent, WGSakeDrinkerComponent>();
        while (query.MoveNext(out var uid, out var state, out var drinker))
        {
            Follow((uid, state), drinker);
        }
    }

    private void OnSake(Entity<WGSakeDrinkerComponent> ent, ref WGGourdSakeEvent args)
    {
        if (_mobState.IsDead(ent))
            return;

        if (!TryComp<WGSakeStateComponent>(ent, out var state))
        {
            state = AddComp<WGSakeStateComponent>(ent);
            state.Spread = ent.Comp.Spread;
            state.SwingCost = ent.Comp.SwingCost;
            Dirty(ent, state);
        }

        state.LastSake = _timing.CurTime;
    }

    /// <summary>Brings an Oni's state in line with how drunk they are now.</summary>
    public void Follow(Entity<WGSakeStateComponent> ent, WGSakeDrinkerComponent drinker)
    {
        var now = _timing.CurTime;
        var phase = _mobState.IsDead(ent) ? WGDrugPhase.None : _alcohol.DrunkPhase(ent);
        // Drunk on something else since they last sobered up, sake doesn't come into it.
        var drunk = ent.Comp.LastSake != null && phase >= WGDrugPhase.Heavy;
        // A pill's own dose is the same one and lasts longer. Writing over it would cut it short.
        if (drunk && !HasLongerDose(ent, drinker.Dose, now + DoseTime))
            _relief.AddDose(ent, drinker.Dose, WolfmedPainReliefTier.Weak, drinker.Relief, DoseTime, 0f);

        if (drunk != ent.Comp.Drunk)
        {
            ent.Comp.Drunk = drunk;
            if (!drunk)
            {
                ent.Comp.Hungover = true;
                ent.Comp.HangoverEnds = now + drinker.Hangover;
            }

            Dirty(ent);
            _aim.Refresh(ent);
            _schools.SetDrunk(ent, drunk);
            _popup.PopupEntity(Loc.GetString(drunk ? "wg-oni-sake-drunk" : "wg-oni-sake-wears-off"), ent, ent, PopupType.Medium);
        }

        // Another drink doesn't cut the bad minutes short.
        if (ent.Comp.Hungover && now >= ent.Comp.HangoverEnds)
        {
            ent.Comp.Hungover = false;
            Dirty(ent);
        }

        if (phase == WGDrugPhase.None && now - ent.Comp.LastSake > DoseTime)
            ent.Comp.LastSake = null;

        if (ent.Comp.LastSake == null && !ent.Comp.Hungover)
            RemComp<WGSakeStateComponent>(ent);
    }

    private bool HasLongerDose(EntityUid uid, string dose, TimeSpan until)
    {
        return TryComp<WolfmedPainReliefComponent>(uid, out var relief) && relief.Doses.TryGetValue(dose, out var other) && other.Ends > until;
    }

    private void OnRejuvenate(Entity<WGSakeStateComponent> ent, ref RejuvenateEvent args)
    {
        _schools.SetDrunk(ent, false);
        RemComp<WGSakeStateComponent>(ent);
    }
}
