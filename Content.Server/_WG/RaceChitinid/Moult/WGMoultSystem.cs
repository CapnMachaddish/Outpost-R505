using System.Linq;
using Content.Server.Administration.Logs;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceChitinid;
using Content.Shared.Actions;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Rejuvenate;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceChitinid.Moult;

/// <summary>
/// The moult: a Chitinid climbs out of its shell. Bruises and cuts on the surface stay behind with it, and the new shell
/// is soft for a while (<see cref="WGSoftShellSystem"/>).
/// </summary>
public sealed partial class WGMoultSystem : EntitySystem
{
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedBodySystem _parts = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private WGChitinidBodySystem _body = default!;
    [Dependency] private WGEmptyShellSystem _shells = default!;
    [Dependency] private WGSoftShellSystem _soft = default!;
    [Dependency] private WoundDamageRoutingSystem _routing = default!;
    [Dependency] private WoundSystem _wounds = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoultComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGMoultComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGMoultComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<WGMoultComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<WGMoultComponent, WGMoultActionEvent>(OnAction);
        SubscribeLocalEvent<WGMoultComponent, WGMoultDoAfterEvent>(OnOut);
    }

    private void OnMapInit(Entity<WGMoultComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGMoultComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    /// <summary>Any new injury to the outside of the body, fire and frost too, starts the wait again.</summary>
    private void OnDamageChanged(Entity<WGMoultComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta is not { } delta || !TryComp<WoundHostComponent>(ent, out var host))
            return;

        foreach (var (type, amount) in delta.DamageDict)
        {
            if (amount <= FixedPoint2.Zero || !host.LocalizedDamageTypes.Contains(type))
                continue;

            ent.Comp.CalmAt = _timing.CurTime + ent.Comp.Calm;
            return;
        }
    }

    /// <summary>A full heal hardens the shell and makes it ready to come off again.</summary>
    private void OnRejuvenate(Entity<WGMoultComponent> ent, ref RejuvenateEvent args)
    {
        RemComp<WGSoftShellComponent>(ent);
        ent.Comp.ReadyAt = TimeSpan.Zero;
        ent.Comp.CalmAt = TimeSpan.Zero;
        _actions.ClearCooldown(ent.Comp.ActionEntity);
    }

    /// <summary>Left unhandled: the wait starts with the empty shell and not with an attempt that was cut short.</summary>
    private void OnAction(Entity<WGMoultComponent> ent, ref WGMoultActionEvent args)
    {
        if (!args.Handled)
            TryStart(ent);
    }

    /// <summary>Starts climbing out, or tells the Chitinid why not.</summary>
    public bool TryStart(Entity<WGMoultComponent> ent)
    {
        if (!CanMoult(ent))
            return false;

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.MoultTime, new WGMoultDoAfterEvent(), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = false,
            MultiplyDelay = false,
        };
        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _body.Tell(ent, Loc.GetString("wg-chitinid-moult-start"));
        _body.Show(ent, Loc.GetString("wg-chitinid-moult-start-others", ("user", Identity.Entity(ent, EntityManager))));
        return true;
    }

    private void OnOut(Entity<WGMoultComponent> ent, ref WGMoultDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (CanMoult(ent))
            Moult(ent);
    }

    /// <summary>Whether the body can moult now, telling it why not.</summary>
    private bool CanMoult(Entity<WGMoultComponent> ent)
    {
        if (!_body.CanAct(ent))
            return false;

        if (Refusal(ent) is not { } refusal)
            return true;

        var minutes = Math.Max(1, (int) Math.Ceiling((ent.Comp.ReadyAt - _timing.CurTime).TotalMinutes));
        _body.Tell(ent, Loc.GetString(refusal, ("minutes", minutes)));
        return false;
    }

    private string? Refusal(Entity<WGMoultComponent> ent)
    {
        if (_timing.CurTime < ent.Comp.ReadyAt)
            return "wg-chitinid-moult-early";

        if (_timing.CurTime < ent.Comp.CalmAt)
            return "wg-chitinid-moult-hurt";

        if (_containers.IsEntityInContainer(ent))
            return "wg-chitinid-moult-room";

        return TryComp<HungerComponent>(ent, out var hunger) && _hunger.GetHunger(hunger) < ent.Comp.MinHunger
            ? "wg-chitinid-moult-hungry"
            : null;
    }

    /// <summary>Takes a body out of its shell at once: mends it, makes it hungry and soft, and leaves the shell behind.</summary>
    public void Moult(Entity<WGMoultComponent> ent)
    {
        ent.Comp.ReadyAt = _timing.CurTime + ent.Comp.Cooldown;
        _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Cooldown);
        if (TryComp<HungerComponent>(ent, out var hunger))
            _hunger.ModifyHunger(ent, -ent.Comp.Hunger, hunger);

        var mended = Mend(ent);
        _soft.Soften(ent, ent.Comp.SoftTime);
        _shells.Leave(ent, ent.Comp.Shell);

        _body.Tell(ent, Loc.GetString("wg-chitinid-moult-done"));
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent.Owner):user} moulted, which mended {mended} damage");
    }

    /// <summary>
    /// Mends bruises and cuts, the worst first, together with the damage they stand for. Anything that still bleeds is left,
    /// and so is every other kind of wound. Returns how much it mended.
    /// </summary>
    private FixedPoint2 Mend(Entity<WGMoultComponent> ent)
    {
        var left = ent.Comp.Mends;
        var wounds = _parts.GetBodyChildren(ent.Owner)
            .Where(part => HasComp<WoundableComponent>(part.Id))
            .SelectMany(part => _wounds.GetWounds(part.Id))
            .Where(wound => ent.Comp.Surface.ContainsKey(wound.Comp.Prototype) && !IsBleeding(wound))
            .OrderByDescending(wound => wound.Comp.Severity)
            .ToList();

        foreach (var wound in wounds)
        {
            if (left <= FixedPoint2.Zero)
                break;

            var part = wound.Comp.HoldingPart;
            var type = ent.Comp.Surface[wound.Comp.Prototype];
            var amount = FixedPoint2.Min(left, wound.Comp.Severity);
            if (!_wounds.TreatWound(wound.Owner, amount))
                continue;

            left -= amount;
            _routing.TryApplyPartDamage(ent.Owner, part, new DamageSpecifier { DamageDict = { [type] = -amount } }, null,
                ignoreResistances: true, healWounds: false);
        }

        return ent.Comp.Mends - left;
    }

    /// <summary>A wound that is only held shut, by a tourniquet or a clamp, bleeds again once that comes off.</summary>
    private bool IsBleeding(EntityUid wound)
    {
        return TryComp<WoundBleedingComponent>(wound, out var bleeding)
               && (bleeding.CurrentRate > 0f || bleeding.Treatment == BleedingTreatment.Clamped)
               || HasComp<WoundInternalBleedingComponent>(wound);
    }
}
