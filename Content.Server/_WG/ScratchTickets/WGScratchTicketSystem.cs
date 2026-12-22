using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server.Administration.Logs;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.ScratchTickets;
using Content.Shared.Cargo.Components;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._WG.ScratchTickets;

/// <summary>Rolls scratch tickets, deals them off a pile, records the scratch and pays a winner out at an ATM.</summary>
public sealed partial class WGScratchTicketSystem : EntitySystem
{
    private static readonly ProtoId<StackPrototype> CashStack = "Credit";
    private static readonly ProtoId<TagPrototype> Trash = "Trash";

    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private WGBankLedgerSystem _ledger = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private TagSystem _tags = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WGScratchTicketComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGScratchTicketComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGScratchTicketComponent, StackCountChangedEvent>(OnCountChanged);
        SubscribeLocalEvent<WGScratchTicketComponent, UseInHandEvent>(OnUseInHand, before: new[] { typeof(ActivatableUISystem) });
        SubscribeLocalEvent<BankATMComponent, InteractUsingEvent>(OnAtmInteractUsing);

        Subs.BuiEvents<WGScratchTicketComponent>(WGScratchTicketUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnUiOpened);
            subs.Event<WGScratchTicketRevealedMessage>(OnRevealed);
        });
    }

    private void OnMapInit(Entity<WGScratchTicketComponent> ent, ref MapInitEvent args)
    {
        // A ticket saved on a map keeps what it rolled.
        if (ent.Comp.Cells.Count != WGScratchTicketRules.CellCount(ent.Comp.Format))
        {
            var winner = WGScratchTicketRules.Roll(ent.Comp.Format, ent.Comp.Symbols, ent.Comp.LoseWeight, new System.Random(_random.Next()), ent.Comp.Cells);
            ent.Comp.Prize = winner < 0 ? 0 : ent.Comp.Symbols[winner].Prize;
        }

        UpdateLook(ent);
    }

    private void OnUiOpened(Entity<WGScratchTicketComponent> ent, ref BoundUIOpenedEvent args)
    {
        Unstack(ent);
        UpdateUi(ent);
    }

    private void OnCountChanged(Entity<WGScratchTicketComponent> ent, ref StackCountChangedEvent args)
    {
        // A pack that has lost tickets is no longer a pack of ten.
        if (TryComp<StackComponent>(ent, out var stack)
            && _proto.TryIndex<StackPrototype>(stack.StackTypeId, out var type)
            && _proto.TryIndex<EntityPrototype>(type.Spawn, out var single))
        {
            _meta.SetEntityName(ent, single.Name);
        }

        UpdateLook(ent);
    }

    /// <summary>Using a pile pulls one ticket into a free hand and opens that.</summary>
    private void OnUseInHand(Entity<WGScratchTicketComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !TryComp<StackComponent>(ent, out var stack) || stack.Count <= 1)
            return;

        args.Handled = true;

        if (!_hands.TryGetEmptyHand(args.User, out _))
        {
            _popup.PopupEntity(Loc.GetString("wg-scratch-ticket-pile-no-hand"), ent, args.User);
            return;
        }

        if (_stack.Split(ent, 1, Transform(args.User).Coordinates, stack) is not { } pulled)
            return;

        if (_hands.TryPickupAnyHand(args.User, pulled, checkActionBlocker: false))
            _interaction.UseInHandInteraction(args.User, pulled, checkUseDelay: false);
    }

    /// <summary>
    /// A ticket that has been looked at no longer stacks: putting it back in a pile would swap a known ticket for a
    /// fresh one. It still sells for what one ticket in a pile does.
    /// </summary>
    private void Unstack(EntityUid uid)
    {
        if (TryComp<StackPriceComponent>(uid, out var each) && TryComp<StaticPriceComponent>(uid, out var price))
            price.Price = each.Price;

        RemComp<StackComponent>(uid);
    }

    private void OnRevealed(Entity<WGScratchTicketComponent> ent, ref WGScratchTicketRevealedMessage args)
    {
        Reveal(ent, args.Actor);
    }

    /// <summary>Marks the ticket scratched and shows what it won.</summary>
    public void Reveal(Entity<WGScratchTicketComponent> ent, EntityUid? user)
    {
        if (ent.Comp.Scratched)
            return;

        ent.Comp.Scratched = true;
        Unstack(ent);
        UpdateLook(ent);
        UpdateUi(ent);

        // A loser is litter: bins, trash bags and the material reclaimer take it.
        if (ent.Comp.Prize <= 0)
            _tags.AddTag(ent.Owner, Trash);

        if (ent.Comp.Prize <= 0 || user == null)
            return;

        _audio.PlayEntity(ent.Comp.WinSound, user.Value, ent);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(user.Value):actor} scratched {ToPrettyString(ent)} and won {ent.Comp.Prize}");
    }

    private void OnExamined(Entity<WGScratchTicketComponent> ent, ref ExaminedEvent args)
    {
        if (!ent.Comp.Scratched)
            args.PushMarkup(Loc.GetString("wg-scratch-ticket-examine-fresh"));
        else if (ent.Comp.Prize > 0)
            args.PushMarkup(Loc.GetString("wg-scratch-ticket-examine-won", ("amount", BankSystemExtensions.ToSpesoString(ent.Comp.Prize))));
        else
            args.PushMarkup(Loc.GetString("wg-scratch-ticket-examine-lost"));
    }

    private void OnAtmInteractUsing(Entity<BankATMComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<WGScratchTicketComponent>(args.Used, out var ticket) || !this.IsPowered(ent, EntityManager))
            return;

        args.Handled = true;

        // A redeemed ticket lingers until the end of the tick; a second use in that tick must not pay again.
        if (EntityManager.IsQueuedForDeletion(args.Used) || TerminatingOrDeleted(args.Used))
            return;

        // A withdraw-only ATM's cash slot is locked: it takes nothing in, tickets included.
        if (ent.Comp.CashSlot.Locked || !ticket.Scratched || ticket.Prize <= 0)
        {
            var refusal = ent.Comp.CashSlot.Locked ? "wg-scratch-ticket-atm-withdraw-only"
                : ticket.Scratched ? "wg-scratch-ticket-atm-lost" : "wg-scratch-ticket-atm-fresh";
            _popup.PopupEntity(Loc.GetString(refusal), ent, args.User);
            _audio.PlayPvs(ent.Comp.ErrorSound, ent);
            return;
        }

        var banked = Redeem((args.Used, ticket), args.User, Transform(ent).Coordinates, ToPrettyString(ent.Owner).ToString());
        _popup.PopupEntity(Loc.GetString(banked ? "wg-scratch-ticket-atm-paid" : "wg-scratch-ticket-atm-paid-cash",
            ("amount", BankSystemExtensions.ToSpesoString(ticket.Prize))), ent, args.User);
        _audio.PlayPvs(ent.Comp.ConfirmSound, ent);
    }

    /// <summary>Whether a ticket is a scratched winner not yet paid out.</summary>
    public bool IsUnpaidWinner(Entity<WGScratchTicketComponent> ticket)
    {
        return ticket.Comp.Scratched && ticket.Comp.Prize > 0
            && !EntityManager.IsQueuedForDeletion(ticket) && !TerminatingOrDeleted(ticket);
    }

    /// <summary>
    /// Pays a scratched winner out and deletes it: into the bank, or as cash at <paramref name="cashAt"/> for an Ironman,
    /// handed to the user when <paramref name="hand"/> is set. True when it went into the bank.
    /// </summary>
    public bool Redeem(Entity<WGScratchTicketComponent> ticket, EntityUid user, EntityCoordinates cashAt, string where,
        bool hand = false)
    {
        // An Ironman's account is frozen: the money comes out as cash.
        bool banked;
        using (_ledger.Reason(WGBankLedgerKind.Reward, Loc.GetString("wg-bank-ledger-note-scratch-ticket")))
            banked = !HasComp<IronmanComponent>(user) && _bank.TryBankDeposit(user, ticket.Comp.Prize, false);
        if (!banked)
        {
            var cash = _stack.Spawn(ticket.Comp.Prize, CashStack, cashAt);
            if (hand)
                _hands.PickupOrDrop(user, cash);
        }

        _adminLog.Add(LogType.ATMUsage, LogImpact.Low,
            $"{ToPrettyString(user):actor} redeemed {ToPrettyString(ticket.Owner)} for {ticket.Comp.Prize} at {where}");
        QueueDel(ticket);
        return banked;
    }

    private void UpdateUi(Entity<WGScratchTicketComponent> ent)
    {
        _ui.SetUiState(ent.Owner, WGScratchTicketUiKey.Key,
            new WGScratchTicketState(ent.Comp.Cells.ToArray(), ent.Comp.Scratched, ent.Comp.Prize));
    }

    private void UpdateLook(Entity<WGScratchTicketComponent> ent)
    {
        var count = _stack.GetCount(ent);
        var look = ent.Comp.Scratched ? ent.Comp.Prize > 0 ? WGScratchTicketLook.Won : WGScratchTicketLook.Lost
            : count >= 20 ? WGScratchTicketLook.Stack20
            : count >= 10 ? WGScratchTicketLook.Stack10
            : count >= 2 ? WGScratchTicketLook.Stack2
            : WGScratchTicketLook.Fresh;
        _appearance.SetData(ent, WGScratchTicketVisuals.State, look);
    }
}
