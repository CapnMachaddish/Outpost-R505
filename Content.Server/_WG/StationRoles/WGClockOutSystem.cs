using Content.Server.Administration.Logs;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Server.Store.Systems;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Store.Components;
using Content.Shared.Verbs;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._WG.StationRoles;

/// <summary>
/// Clocking out early: a member of a station's staff takes their cut of its pot in cash, by the time they put in against
/// everyone still on duty, is paid the wages they are owed, and leaves the payroll.
/// </summary>
public sealed partial class WGClockOutSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private StoreSystem _store = default!;
    [Dependency] private WGStationSalarySystem _salaries = default!;

    private const string Cash = "SpaceCash";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGClockOutComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
    }

    private void OnGetVerbs(Entity<WGClockOutComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !OnDuty(ent, args.User) || !this.IsPowered(ent, EntityManager))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-clock-out-verb", ("cash", Cut(ent, user) * ent.Comp.CashEach)),
            Message = Loc.GetString("wg-clock-out-verb-message"),
            ConfirmationPopup = true,
            Act = () => TryClockOut(ent, user),
        });
    }

    /// <summary>Whether a body is on duty in one of the jobs that share the pot: alive, with its own player in it and connected.</summary>
    private bool OnDuty(Entity<WGClockOutComponent> ent, EntityUid body)
    {
        return TryComp<WGStationRoleComponent>(body, out var role) && ent.Comp.Jobs.Contains(role.Job)
               && TryComp<ActorComponent>(body, out var actor) && actor.PlayerSession.UserId == role.User
               && actor.PlayerSession.Status == SessionStatus.InGame && TryComp<MobStateComponent>(body, out var state)
               && state.CurrentState != MobState.Dead;
    }

    /// <summary>A body's cut of the pot, in whole units of its currency.</summary>
    public int Cut(Entity<WGClockOutComponent> ent, EntityUid body)
    {
        if (!TryComp<WGStationRoleComponent>(body, out var own) || !TryComp<StoreComponent>(ent, out var store)
            || !store.Balance.TryGetValue(ent.Comp.Currency, out var balance))
            return 0;

        var total = 0L;
        var roles = EntityQueryEnumerator<WGStationRoleComponent>();
        while (roles.MoveNext(out var uid, out var role))
        {
            // A body left behind, dead or disconnected keeps its hours but no claim, or a respawned player would have two.
            if (OnDuty(ent, uid))
                total += role.DutySeconds;
        }

        return total <= 0 ? 0 : (int) (balance.Int() * (long) own.DutySeconds / total);
    }

    /// <summary>Clocks a member of the staff out. False if they aren't on duty here.</summary>
    public bool TryClockOut(Entity<WGClockOutComponent> ent, EntityUid body)
    {
        if (!OnDuty(ent, body) || !TryComp<StoreComponent>(ent, out var store))
            return false;

        var cut = Cut(ent, body);
        if (cut > 0)
        {
            store.Balance[ent.Comp.Currency] -= cut;
            foreach (var stack in _stacks.SpawnMultiple(Cash, cut * ent.Comp.CashEach, Transform(body).Coordinates))
                _hands.PickupOrDrop(body, stack);
            // Whoever has the store open would otherwise see the old balance.
            _store.CloseUi(ent, store);
        }

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(body):player} clocked out at {ToPrettyString(ent)} with {cut} {ent.Comp.Currency} of its pot");
        _salaries.ClockOut((body, Comp<WGStationRoleComponent>(body)));
        _popup.PopupEntity(Loc.GetString("wg-clock-out-done", ("cash", cut * ent.Comp.CashEach)), ent, body, PopupType.Medium);
        return true;
    }
}
