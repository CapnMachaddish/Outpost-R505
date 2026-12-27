using System.Linq;
using Content.Server._WG.BankLedger;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.ShipCommand;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Repair credit: a card worth a set sum of repairs to one ship, which a contract pays out in place of cash (Contracts
/// module). It can't be turned back into money: credit spent on work that isn't done goes back on a card, and only the cash
/// part of a repair is refunded in cash.
/// </summary>
public sealed partial class WGDrydockSystem
{
    private static readonly EntProtoId RepairCredit = "WGDrydockRepairCredit";

    private void InitializeCredit()
    {
        SubscribeLocalEvent<WGRepairCreditComponent, ExaminedEvent>(OnCreditExamined);
    }

    private void OnCreditExamined(Entity<WGRepairCreditComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(ent.Comp is { Value: > 0, ShipName: { } ship } && Exists(ent.Comp.Ship)
            ? Loc.GetString("wg-drydock-credit-examine", ("value", ent.Comp.Value.ToString("N0")), ("ship", ship))
            : Loc.GetString("wg-drydock-credit-examine-void"));
    }

    /// <summary>The ship a mob would be issued a voucher or credit for; null when they own none and are aboard none.</summary>
    public EntityUid? RepairShip(EntityUid mob) => VoucherShip(mob);

    /// <summary>Hands a mob repair credit for a ship, on the card they already hold for it if they have one.</summary>
    public EntityUid GiveCredit(EntityUid mob, EntityUid ship, int value)
    {
        if (CreditsFor(mob, ship).FirstOrDefault() is { Owner.Valid: true } held)
        {
            held.Comp.Value += value;
            return held;
        }

        var item = SpawnAttachedTo(RepairCredit, Transform(mob).Coordinates);
        var credit = EnsureComp<WGRepairCreditComponent>(item);
        credit.Value = value;
        credit.Ship = ship;
        credit.ShipName = Name(ship);
        _hands.PickupOrDrop(mob, item);
        return item;
    }

    /// <summary>Thalers of repairs to a ship a mob carries.</summary>
    public int CreditHeld(EntityUid mob, EntityUid ship)
    {
        return CreditsFor(mob, ship).Sum(card => card.Comp.Value);
    }

    /// <summary>The cards a mob carries with credit left for a ship.</summary>
    private List<Entity<WGRepairCreditComponent>> CreditsFor(EntityUid mob, EntityUid ship)
    {
        var credits = new List<Entity<WGRepairCreditComponent>>();
        foreach (var item in _inventory.GetHandOrInventoryEntities(mob).Concat(_borgItems.StowedItems(mob)))
        {
            if (TryComp<WGRepairCreditComponent>(item, out var comp) && comp.Value > 0 && comp.Ship == ship)
                credits.Add((item, comp));
        }

        return credits;
    }

    /// <summary>
    /// What a repair would take from the actor's bank: nothing with a voucher for the ship on them, else its price less
    /// their credit for the ship.
    /// </summary>
    private int RepairDue(EntityUid actor, EntityUid ship, int price)
    {
        return FindRepairVoucher(actor, ship) != null ? 0 : Math.Max(0, price - CreditHeld(actor, ship));
    }

    /// <summary>Starts a repair paid from the actor's credit for this ship, and from their bank for the rest.</summary>
    private bool TryStartCreditRepair(EntityUid console, WGDrydockConsoleComponent comp, EntityUid ship, EntityUid actor,
        List<WGDrydockWorkItem> items)
    {
        var credits = CreditsFor(actor, ship);
        var basePrice = WorkPrice(console, ship, comp, null, items);
        var price = _shipServices.Quote(console, actor, WGShipServiceKind.Drydock, basePrice, out var rule);
        var credit = Math.Min(price, credits.Sum(card => card.Comp.Value));
        var due = price - credit;
        bool charged;
        using (EntityManager.System<WGBankLedgerSystem>().Reason(WGBankLedgerKind.Purchase, Loc.GetString("wg-bank-ledger-note-drydock")))
            charged = due <= 0 || TryCharge(console, comp, actor, due);

        if (!charged)
            return false;

        var left = credit;
        foreach (var card in credits)
        {
            var taken = Math.Min(left, card.Comp.Value);
            left -= taken;
            card.Comp.Value -= taken;
            if (card.Comp.Value <= 0)
                QueueDel(card);
        }

        StartJob(console, comp, ship, actor, items, due, refundScale: basePrice > 0 ? due / (float) basePrice : 0f);
        if (TryComp<WGDrydockJobComponent>(console, out var job))
        {
            job.Credit = credit;
            job.CreditScale = basePrice > 0 ? credit / (double) basePrice : 0d;
        }

        _shipServices.Record(console, actor, WGShipServiceKind.Drydock, ServiceName(null), basePrice, due, rule);
        _popup.PopupCursor(Loc.GetString("wg-drydock-credit-used", ("credit", credit.ToString("N0")), ("cash", due.ToString("N0"))), actor, PopupType.Medium);
        return true;
    }

    /// <summary>Notes the credit share of work a job won't do, handed back once the job ends.</summary>
    private static void OweCredit(WGDrydockJobComponent job, IEnumerable<WGDrydockWorkItem> undone)
    {
        job.CreditOwed += undone.Sum(item => item.Cost) * job.CreditScale;
    }

    /// <summary>Puts the credit a job didn't use back on its payer's card.</summary>
    private void ReturnCredit(WGDrydockJobComponent job)
    {
        var back = Math.Min(job.Credit, (int) Math.Floor(job.CreditOwed));
        if (back <= 0 || job.Payer is not { } payer || TerminatingOrDeleted(payer) || TerminatingOrDeleted(job.Ship))
            return;

        GiveCredit(payer, job.Ship, back);
        _popup.PopupEntity(Loc.GetString("wg-drydock-credit-returned", ("credit", back.ToString("N0"))), payer, payer, PopupType.Medium);
    }
}
