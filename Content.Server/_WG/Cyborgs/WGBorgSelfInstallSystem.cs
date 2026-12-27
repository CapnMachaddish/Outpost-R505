using Content.Server.Administration.Logs;
using Content.Server.Silicons.Borgs;
using Content.Shared._NF.Interaction.Systems;
using Content.Shared._WG.Cyborgs;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.PowerCell;
using Content.Shared.PowerCell.Components;
using Content.Shared.Radio.EntitySystems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Verbs;
using Content.Shared.Wires;
using Robust.Shared.Containers;

namespace Content.Server._WG.Cyborgs;

/// <summary>
/// Lets a cyborg fit a module or power cell into its own chassis, by using a held one on itself or from the item's
/// verb. It needs its panel open, as anyone else would, and has to stand still, so it is no swap to make in a fight.
/// </summary>
public sealed partial class WGBorgSelfInstallSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private BorgSystem _borg = default!;
    [Dependency] private HandPlaceholderSystem _placeholders = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private static readonly TimeSpan InstallTime = TimeSpan.FromSeconds(5);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BorgChassisComponent, InteractUsingEvent>(OnInteractUsing,
            before: new[] { typeof(ItemSlotsSystem), typeof(EncryptionKeySystem) });
        SubscribeLocalEvent<BorgModuleComponent, GetVerbsEvent<InteractionVerb>>(OnModuleVerbs);
        SubscribeLocalEvent<PowerCellComponent, GetVerbsEvent<InteractionVerb>>(OnCellVerbs);
        SubscribeLocalEvent<BorgChassisComponent, WGBorgSelfInstallDoAfterEvent>(OnInstallDoAfter);
    }

    private void OnInteractUsing(Entity<BorgChassisComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || args.User != ent.Owner || !Installable(args.Used))
            return;

        args.Handled = true;
        TryStart(ent, args.Used);
    }

    private void OnModuleVerbs(Entity<BorgModuleComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        AddVerb(ent, ref args);
    }

    private void OnCellVerbs(Entity<PowerCellComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        AddVerb(ent, ref args);
    }

    private void AddVerb(EntityUid item, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !HasComp<BorgChassisComponent>(args.User) || !InReach(args.User, item))
            return;

        var user = args.User;
        var open = PanelOpen(user);
        args.Verbs.Add(new InteractionVerb
        {
            Act = () => TryStart(user, item),
            Text = Loc.GetString("wg-borg-self-install-verb"),
            Message = open ? null : Loc.GetString("borg-panel-not-open"),
            Disabled = !open,
        });
    }

    /// <summary>Starts fitting a module or cell the cyborg holds, or that lies next to it, into its own chassis.</summary>
    public bool TryStart(EntityUid borg, EntityUid item)
    {
        if (!TryComp<BorgChassisComponent>(borg, out var chassis) || !Installable(item) || !InReach(borg, item))
            return false;

        if (!PanelOpen(borg))
        {
            _popup.PopupEntity(Loc.GetString("borg-panel-not-open"), borg, borg);
            return false;
        }

        // Says why when it doesn't fit.
        if (HasComp<BorgModuleComponent>(item) && !_borg.CanInsertModule(borg, item, chassis, user: borg))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, borg, InstallTime,
            new WGBorgSelfInstallDoAfterEvent(), borg, item, item)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        });
    }

    private void OnInstallDoAfter(Entity<BorgChassisComponent> ent, ref WGBorgSelfInstallDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Used is not { } item ||
            TerminatingOrDeleted(item) || !PanelOpen(ent) || !InReach(ent, item))
            return;

        args.Handled = true;
        var installed = HasComp<BorgModuleComponent>(item) ? InstallModule(ent, item) : InstallCell(ent, item);
        if (!installed)
            return;

        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} installed {ToPrettyString(item)} into itself");
        _borg.UpdateUI(ent, ent.Comp);
    }

    private bool InstallModule(Entity<BorgChassisComponent> ent, EntityUid module)
    {
        if (!_borg.CanInsertModule(ent, module, ent.Comp, user: ent.Owner) || !Release(ent, module))
            return false;

        _borg.InsertModule(ent, module);
        return true;
    }

    /// <summary>
    /// Swaps the cell in one go: without one the cyborg loses its modules, and the hand holding the new cell. So the module
    /// it had out comes out again, and the old cell goes in the new one's hand or another that takes it, if one is empty.
    /// </summary>
    private bool InstallCell(Entity<BorgChassisComponent> borg, EntityUid cell)
    {
        _hands.IsHolding(borg, cell, out var held);
        var hand = held?.Name;
        var module = borg.Comp.SelectedModule;
        if (!TryComp<PowerCellSlotComponent>(borg, out var cellSlot) ||
            !_slots.TryGetSlot(borg, cellSlot.CellSlotId, out var slot) ||
            !_slots.CanInsert(borg, cell, null, slot, swap: true) ||
            !Release(borg, cell))
            return false;

        _slots.TryEject(borg, slot, null, out var old);
        if (!_slots.TryInsert(borg, slot, cell, null))
            return false;

        TakeOutAgain(borg, module);
        if (old is { } spent && _placeholders.WgTryPickup(borg, spent, hand) && _hands.IsHolding(borg, spent, out var taken))
            _hands.TrySetActiveHand(borg, taken.Name);

        return true;
    }

    /// <summary>Selects the module the cyborg had out before it lost power, unless the new cell is flat.</summary>
    private void TakeOutAgain(Entity<BorgChassisComponent> borg, EntityUid? module)
    {
        if (module is not { } last || borg.Comp.SelectedModule == last || !TryComp<BorgModuleComponent>(last, out var comp) || !comp.Installed)
            return;

        _borg.UnselectModule(borg, borg.Comp);
        _borg.SelectModule(borg, last, borg.Comp);
    }

    private bool Installable(EntityUid item)
    {
        return HasComp<BorgModuleComponent>(item) || HasComp<PowerCellComponent>(item);
    }

    private bool PanelOpen(EntityUid borg)
    {
        return !TryComp<WiresPanelComponent>(borg, out var panel) || panel.Open;
    }

    /// <summary>In the cyborg's own hands or lying loose, never in someone else's hands, a locker or a machine.</summary>
    private bool InReach(EntityUid borg, EntityUid item)
    {
        return !_container.IsEntityInContainer(item) || _hands.IsHolding(borg, item);
    }

    private bool Release(EntityUid borg, EntityUid item)
    {
        return !_hands.IsHolding(borg, item) || _hands.TryDrop(borg, item);
    }
}
