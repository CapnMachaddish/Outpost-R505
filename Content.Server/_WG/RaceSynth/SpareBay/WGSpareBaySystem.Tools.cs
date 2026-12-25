using System.Linq;
using Content.Server._NF.CryoSleep;
using Content.Server.Body.Components;
using Content.Server.Hands.Systems;
using Content.Shared._WG.RaceSynth.SpareBay;
using Content.Shared._WG.Synthetics;
using Content.Shared.CombatMode;
using Content.Shared.Cuffs.Components;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Input;
using Content.Shared.Interaction.Components;
using Content.Shared.Mobs;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Standing;
using Robust.Shared.Containers;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.RaceSynth.SpareBay;

/// <summary>
/// The tools themselves. Every way out ends in the shutdown of <see cref="WGSpareToolsOutComponent"/>, which puts each
/// tool back in its module and takes the extra hands off.
/// </summary>
public sealed partial class WGSpareBaySystem
{
    private static readonly TimeSpan DrawInterval = TimeSpan.FromSeconds(1);

    /// <summary>Charge the cell has to hold before the tools come out.</summary>
    private const float MinCharge = 10f;

    private readonly List<Entity<WGSpareToolsOutComponent>> _due = new();

    private void InitializeTools()
    {
        SubscribeLocalEvent<WGSpareBayComponent, WGSpareToolsActionEvent>(OnToolsAction);
        SubscribeLocalEvent<WGSpareBayComponent, EmpPulseEvent>(OnEmp);
        SubscribeLocalEvent<WGSpareBayComponent, RejuvenateEvent>(OnRejuvenate);

        SubscribeLocalEvent<WGSpareToolsOutComponent, ComponentShutdown>(OnToolsShutdown);
        SubscribeLocalEvent<WGSpareToolsOutComponent, ExaminedEvent>(OnBodyExamined);
        SubscribeLocalEvent<WGSpareToolsOutComponent, WGChassisBayToggledEvent>(OnBayToggled);
        SubscribeLocalEvent<WGSpareToolsOutComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGSpareToolsOutComponent, BeforeGibbedEvent>(OnGibbed);
        SubscribeLocalEvent<WGSpareToolsOutComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<WGSpareToolsOutComponent, PlayerDetachedEvent>(OnDetached);
        SubscribeLocalEvent<WGSpareToolsOutComponent, CryosleepBeforeMindRemovedEvent>(OnCryosleep);
        SubscribeLocalEvent<WGSpareToolsOutComponent, EntGotInsertedIntoContainerMessage>(OnBodyPutAway);
        SubscribeLocalEvent<WGSpareToolsOutComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGSpareToolsOutComponent, DropHandItemsEvent>(OnDropHands);
        SubscribeLocalEvent<WGSpareToolsOutComponent, DisarmedEvent>(OnDisarmed, before: new[] { typeof(HandsSystem) });
        SubscribeLocalEvent<WGSpareToolsOutComponent, DidUnequipHandEvent>(OnUnequipHand);
        SubscribeLocalEvent<WGSpareToolsOutComponent, HandCountChangedEvent>(OnHandCount);

        CommandBinds.Builder
            .BindBefore(ContentKeyFunctions.Drop, new PointerInputCmdHandler(OnDropPressed), typeof(SharedHandsSystem))
            .Register<WGSpareBaySystem>();
    }

    private static void ShutdownTools()
    {
        CommandBinds.Unregister<WGSpareBaySystem>();
    }

    #region Out

    private void OnToolsAction(Entity<WGSpareBayComponent> ent, ref WGSpareToolsActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (HasComp<WGSpareToolsOutComponent>(ent))
            Fold(ent);
        else
            TryUnfold(ent);
    }

    /// <summary>Why the tools can't come out now, or null when they can.</summary>
    public LocId? UnfoldRefusal(Entity<WGSpareBayComponent> ent)
    {
        if (_ready.Reason(ent) is { } reason)
            return reason;

        if (GetModule(ent.Comp.Cradle) == null)
            return "wg-spare-refuse-empty";

        if (BayOpen(ent))
            return "wg-spare-refuse-bay-open";

        if (_timing.CurTime < ent.Comp.LockedUntil)
            return "wg-spare-refuse-locked";

        if (_containers.IsEntityInContainer(ent))
            return "wg-spare-refuse-inside";

        if (!TryComp(ent, out HandsComponent? hands) || hands.Count == 0)
            return "wg-spare-refuse-no-hands";

        if (!_cells.TryGetBattery(ent, out var cell) || cell.Value.Comp.CurrentCharge < MinCharge)
            return "wg-synth-refuse-low-power";

        return null;
    }

    /// <summary>Folds the module's tools out onto extra hands. False, with the reason shown, when they stay in.</summary>
    public bool TryUnfold(Entity<WGSpareBayComponent> ent)
    {
        if (HasComp<WGSpareToolsOutComponent>(ent))
            return false;

        if (UnfoldRefusal(ent) is { } refusal)
        {
            _ready.Tell(ent, refusal);
            return false;
        }

        if (GetModule(ent.Comp.Cradle) is not { } module || !TryComp(module, out ItemBorgModuleComponent? items) ||
            !TryComp(ent.Comp.Cradle, out WGSpareCradleComponent? cradle) || !TryComp(ent, out HandsComponent? hands))
            return false;

        var tools = AddComp<WGSpareToolsOutComponent>(ent);
        tools.Module = module;
        tools.NextDraw = _timing.CurTime + DrawInterval;

        foreach (var item in _borgs.WgStowedItems((module, items)))
        {
            // Marked whether or not it comes out: nothing made in the module adds to what the module sells for.
            EnsureComp<WGSpareToolComponent>(item);
            if (Prototype(item) is not { } prototype || !_modules.IsTool(prototype))
                continue;

            var name = $"wg-spare-{tools.Hands.Count}";
            _hands.AddHand(ent, name, HandLocation.Middle, hands);
            tools.Hands[name] = item;
            _containers.Remove(item, items.ProvidedContainer, reparent: false, force: true);

            // Asked first, as the hands log an error over an item that refuses, such as a lubed one.
            if (_hands.TryGetHand(ent, name, out var hand, hands) && hand.Container is { } slot && _containers.CanInsert(item, slot))
                _hands.DoPickup(ent, hand, item, hands);

            if (hand?.HeldEntity == item)
                EnsureComp<UnremoveableComponent>(item);
            else
                tools.Stale = true;
        }

        if (tools.Hands.Count == 0)
        {
            RemComp(ent, tools);
            _ready.Tell(ent, "wg-spare-refuse-no-tools");
            return false;
        }

        _actions.SetToggled(ent.Comp.Action, true);
        _audio.PlayPvs(cradle.FoldSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-spare-out"), ent, ent);
        return true;
    }

    #endregion

    #region In

    /// <summary>Folds the tools in. Safe to call when they are.</summary>
    public void Fold(EntityUid body, LocId? reason = null)
    {
        if (!TryComp(body, out WGSpareToolsOutComponent? tools) || tools.Folding)
            return;

        RemComp(body, tools);
        if (reason is { } text)
            _ready.Tell(body, text, PopupType.MediumCaution);
    }

    private void OnToolsShutdown(Entity<WGSpareToolsOutComponent> ent, ref ComponentShutdown args)
    {
        // A deleted body takes its hands, its cradle and the module with it.
        if (ent.Comp.Folding || TerminatingOrDeleted(ent))
            return;

        ent.Comp.Folding = true;
        foreach (var (hand, item) in ent.Comp.Hands)
        {
            Stow(ent.Comp.Module, item);
            _hands.RemoveHand(ent, hand);
        }

        if (!TryComp(ent, out WGSpareBayComponent? bay))
            return;

        _actions.SetToggled(bay.Action, false);
        if (TryComp(bay.Cradle, out WGSpareCradleComponent? cradle))
            _audio.PlayPvs(cradle.FoldSound, ent);
    }

    /// <summary>Puts a tool back in its module from wherever it is. Without a module there is nothing it belongs to.</summary>
    private void Stow(EntityUid module, EntityUid tool)
    {
        if (TerminatingOrDeleted(tool))
            return;

        RemComp<UnremoveableComponent>(tool);
        if (TerminatingOrDeleted(module) || !TryComp(module, out ItemBorgModuleComponent? items) ||
            !_containers.Insert(tool, items.ProvidedContainer, force: true))
            QueueDel(tool);
    }

    private void OnBayToggled(Entity<WGSpareToolsOutComponent> ent, ref WGChassisBayToggledEvent args) => Fold(ent);

    private void OnMobState(Entity<WGSpareToolsOutComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Fold(ent);
    }

    private void OnGibbed(Entity<WGSpareToolsOutComponent> ent, ref BeforeGibbedEvent args) => Fold(ent);

    private void OnPolymorphed(Entity<WGSpareToolsOutComponent> ent, ref PolymorphedEvent args) => Fold(ent);

    private void OnDetached(Entity<WGSpareToolsOutComponent> ent, ref PlayerDetachedEvent args) => Fold(ent);

    private void OnCryosleep(Entity<WGSpareToolsOutComponent> ent, ref CryosleepBeforeMindRemovedEvent args) => Fold(ent);

    private void OnBodyPutAway(Entity<WGSpareToolsOutComponent> ent, ref EntGotInsertedIntoContainerMessage args) => Fold(ent);

    /// <summary>Cuffs go on two hands, so the extra ones have to be gone before the cuffs count them.</summary>
    private void OnInserted(Entity<WGSpareToolsOutComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!TryComp(ent, out CuffableComponent? cuffs) || args.Container != cuffs.Container)
            return;

        Fold(ent, "wg-spare-in-cuffed");
        _cuffs.UpdateCuffState(ent, cuffs);
    }

    /// <summary>Falling or being stunned makes anyone drop what they hold. A Synth's tools go in.</summary>
    private void OnDropHands(Entity<WGSpareToolsOutComponent> ent, ref DropHandItemsEvent args) => Fold(ent);

    /// <summary>A shove that would knock an item out of a hand knocks the tools in, and keeps them in for a moment.</summary>
    private void OnDisarmed(Entity<WGSpareToolsOutComponent> ent, ref DisarmedEvent args)
    {
        if (args.Handled || !_hands.TryGetActiveItem(ent.Owner, out var held) || !ent.Comp.Hands.ContainsValue(held.Value))
            return;

        args.Handled = true;
        args.PopupPrefix = "disarm-action-";
        if (TryComp(ent, out WGSpareBayComponent? bay) && TryComp(bay.Cradle, out WGSpareCradleComponent? cradle))
            Lock((ent, bay), cradle.DisarmLock);

        Fold(ent, "wg-spare-in-disarmed");
    }

    private void OnUnequipHand(Entity<WGSpareToolsOutComponent> ent, ref DidUnequipHandEvent args)
    {
        if (!ent.Comp.Folding && ent.Comp.Hands.ContainsKey(args.Hand.Name))
            ent.Comp.Stale = true;
    }

    /// <summary>No tools without a hand of the body's own.</summary>
    private void OnHandCount(Entity<WGSpareToolsOutComponent> ent, ref HandCountChangedEvent args)
    {
        if (!ent.Comp.Folding && TryComp(ent, out HandsComponent? hands) && hands.Count <= ent.Comp.Hands.Count)
            Fold(ent);
    }

    /// <summary>The drop key folds the tools in when one of them is in the active hand.</summary>
    private bool OnDropPressed(ICommonSession? session, EntityCoordinates coords, EntityUid uid)
    {
        if (session?.AttachedEntity is not { } user || !TryComp(user, out WGSpareToolsOutComponent? tools) ||
            !_hands.TryGetActiveItem(user, out var held) || !tools.Hands.ContainsValue(held.Value))
            return false;

        Fold(user);
        return true;
    }

    private void OnEmp(Entity<WGSpareBayComponent> ent, ref EmpPulseEvent args)
    {
        if (GetModule(ent.Comp.Cradle) == null || !TryComp(ent.Comp.Cradle, out WGSpareCradleComponent? cradle))
            return;

        args.Affected = true;
        Lock(ent, cradle.EmpLock);
        Fold(ent);
        _ready.Tell(ent, "wg-spare-in-emp", PopupType.MediumCaution);
    }

    private void Lock(Entity<WGSpareBayComponent> ent, TimeSpan time)
    {
        var until = _timing.CurTime + time;
        if (until <= ent.Comp.LockedUntil)
            return;

        ent.Comp.LockedUntil = until;
        _actions.SetCooldown(ent.Comp.Action, time);
    }

    private void OnRejuvenate(Entity<WGSpareBayComponent> ent, ref RejuvenateEvent args) => ent.Comp.LockedUntil = TimeSpan.Zero;

    #endregion

    private void OnBodyExamined(Entity<WGSpareToolsOutComponent> ent, ref ExaminedEvent args)
    {
        var tools = string.Join(", ", ent.Comp.Hands.Values.Where(tool => Exists(tool)).Select(tool => Name(tool)));
        args.PushMarkup(Loc.GetString("wg-spare-examine", ("target", Identity.Entity(ent, EntityManager)), ("tools", tools)));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _due.Clear();
        var query = EntityQueryEnumerator<WGSpareToolsOutComponent>();
        while (query.MoveNext(out var uid, out var tools))
        {
            if (tools.Stale || _timing.CurTime >= tools.NextDraw)
                _due.Add((uid, tools));
        }

        foreach (var ent in _due)
        {
            if (ent.Comp.Stale)
                DropLostHands(ent);

            if (!ent.Comp.Folding && _timing.CurTime >= ent.Comp.NextDraw)
                Draw(ent);
        }
    }

    /// <summary>Takes off each extra hand whose tool has left it, so it never becomes a spare hand. A tool that slipped goes back in its module.</summary>
    private void DropLostHands(Entity<WGSpareToolsOutComponent> ent)
    {
        ent.Comp.Stale = false;
        foreach (var (name, item) in ent.Comp.Hands.ToArray())
        {
            if (_hands.TryGetHand(ent, name, out var hand) && hand.HeldEntity == item && !TerminatingOrDeleted(item))
                continue;

            ent.Comp.Hands.Remove(name);
            Stow(ent.Comp.Module, item);
            _hands.RemoveHand(ent, name);
        }

        if (ent.Comp.Hands.Count == 0)
            Fold(ent);
    }

    /// <summary>One second of tools out.</summary>
    private void Draw(Entity<WGSpareToolsOutComponent> ent)
    {
        ent.Comp.NextDraw = _timing.CurTime + DrawInterval;
        if (_ready.Reason(ent) != null || !TryComp(ent, out WGSpareBayComponent? bay) ||
            !TryComp(bay.Cradle, out WGSpareCradleComponent? cradle))
        {
            Fold(ent);
            return;
        }

        if (!_cells.TryGetBattery(ent, out var cell) || cell.Value.Comp.CurrentCharge <= cradle.DrawRate)
        {
            Fold(ent, "wg-spare-in-power");
            return;
        }

        _battery.ChangeCharge(cell.Value.Owner, -cradle.DrawRate, cell.Value.Comp);
    }
}