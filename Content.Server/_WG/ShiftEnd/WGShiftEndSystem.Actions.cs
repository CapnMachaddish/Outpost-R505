using Content.Server._NF.CryoSleep;
using Content.Server._WG.BankLedger;
using Content.Server.Station.Components;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Bank.BUI;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared._WG.ScratchTickets;
using Content.Shared.Database;
using Content.Shared.Mobs.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.ShiftEnd;

/// <summary>What each button on the shift-end panel does. Every one runs the same code its console or terminal runs.</summary>
public sealed partial class WGShiftEndSystem
{
    /// <summary>The body a player acts with from the panel, if it can bank.</summary>
    private EntityUid? Actor(ICommonSession session)
    {
        return Active && session.AttachedEntity is { } body && CanBank(body) ? body : null;
    }

    private void Tell(EntityUid body, string message)
    {
        _popup.PopupEntity(message, body, body);
    }

    public void SellShip(ICommonSession session)
    {
        if (!Active || session.AttachedEntity is not { } body || !MayOpen(body))
            return;

        // An AI is told by the sale itself, which ends its round.
        var ai = !CanBank(body);
        if (!_shipyard.TryShiftEndSell(body, out var refusal))
            Tell(session.AttachedEntity ?? body, refusal ?? Loc.GetString("wg-shift-end-ship-refused"));
        else if (!ai)
            Tell(body, Loc.GetString("wg-shift-end-ship-sold"));
    }

    public void SellVehicle(ICommonSession session, NetEntity vehicle)
    {
        if (Actor(session) is not { } body || !TryGetEntity(vehicle, out var uid))
            return;

        if (!_vehicles.TryRemoteSell(body, uid.Value, out var refusal) && refusal != null)
            Tell(body, refusal);
    }

    public void Withdraw(ICommonSession session, int amount)
    {
        if (Actor(session) is not { } body || amount <= 0)
            return;

        using var ledgerReason = EntityManager.System<WGBankLedgerSystem>().Reason(WGBankLedgerKind.Cash, Loc.GetString("wg-bank-ledger-note-shift-end"));
        if (!_bank.WgGivesCash || !_bank.TryBankWithdraw(body, amount))
        {
            Tell(body, Loc.GetString("bank-atm-menu-transaction-denied"));
            return;
        }

        var cash = _stack.Spawn(amount, CashStack, Transform(body).Coordinates);
        _hands.PickupOrDrop(body, cash);
        Tell(body, Loc.GetString("bank-atm-menu-withdraw-successful"));
        _adminLog.Add(LogType.ATMUsage, LogImpact.Low, $"{ToPrettyString(body):actor} withdrew {amount} from the shift-end panel");
    }

    /// <summary>Banks every credit stack in the player's hands and pockets, less the deposit ATM's taxes.</summary>
    public void Deposit(ICommonSession session)
    {
        if (Actor(session) is not { } body)
            return;

        var stacks = new List<EntityUid>();
        var total = 0;
        foreach (var item in Carried(body))
        {
            if (!IsCash(item, out var stack))
                continue;

            stacks.Add(item);
            total += stack.Count;
        }

        if (total <= 0)
        {
            Tell(body, Loc.GetString("wg-shift-end-no-cash"));
            return;
        }

        var taxes = new List<(SectorBankAccount Account, int Tax)>();
        var deposit = total;
        if (_proto.TryIndex(AtmProto, out var atm)
            && atm.TryComp<BankATMComponent>(out var atmComp, EntityManager.ComponentFactory))
        {
            foreach (var (account, coeff) in atmComp.TaxAccounts)
            {
                if (!float.IsFinite(coeff) || coeff <= 0f)
                    continue;

                var tax = (int) Math.Floor(total * coeff);
                taxes.Add((account, tax));
                deposit -= tax;
            }
        }

        bool deposited;
        using (EntityManager.System<WGBankLedgerSystem>().Reason(WGBankLedgerKind.Cash, Loc.GetString("wg-bank-ledger-note-shift-end")))
            deposited = _bank.TryBankDeposit(body, Math.Max(0, deposit));

        if (!deposited)
        {
            Tell(body, Loc.GetString("bank-atm-menu-transaction-denied"));
            return;
        }

        foreach (var (account, tax) in taxes)
            _bank.TrySectorDeposit(account, tax, LedgerEntryType.AtmTax);

        foreach (var stack in stacks)
            QueueDel(stack);

        Tell(body, Loc.GetString("bank-atm-menu-deposit-successful"));
        _adminLog.Add(LogType.ATMUsage, LogImpact.Low, $"{ToPrettyString(body):actor} deposited {deposit} from the shift-end panel");
    }

    public void MoveSavings(ICommonSession session, int amount, bool toSavings)
    {
        if (Actor(session) is not { } body)
            return;

        _savings.RemoteTransfer(body, amount, toSavings, () =>
        {
            if (_open.TryGetValue(session, out var eui))
                eui.StateDirty();
        });
    }

    /// <summary>Pays out every scratched winner the player carries.</summary>
    public void CashTickets(ICommonSession session)
    {
        if (Actor(session) is not { } body)
            return;

        var paid = 0;
        foreach (var item in new List<EntityUid>(Carried(body)))
        {
            if (!TryComp<WGScratchTicketComponent>(item, out var ticket) || !_tickets.IsUnpaidWinner((item, ticket)))
                continue;

            paid += ticket.Prize;
            _tickets.Redeem((item, ticket), body, Transform(body).Coordinates, "the shift-end panel", hand: true);
        }

        Tell(body, paid > 0
            ? Loc.GetString("wg-shift-end-tickets-paid", ("amount", BankSystemExtensions.ToSpesoString(paid)))
            : Loc.GetString("wg-shift-end-no-tickets"));
    }

    public void CollectContracts(ICommonSession session)
    {
        if (Actor(session) is not { } body)
            return;

        if (_contracts.CollectOwed(body) <= 0)
            Tell(body, Loc.GetString("wg-shift-end-no-contract-pay"));
    }

    public void BuyBox(ICommonSession session, EntProtoId box)
    {
        if (Actor(session) is not { } body)
            return;

        // Only the sizes the deposit console sells.
        if (!_proto.TryIndex(BoxConsoleProto, out var consoleProto)
            || !consoleProto.TryComp<SafetyDepositConsoleComponent>(out var console, EntityManager.ComponentFactory)
            || box != console.SmallBoxProto && box != console.MediumBoxProto && box != console.LargeBoxProto)
        {
            return;
        }

        _boxes.RemotePurchase(body, box);
    }

    public void StoreBox(ICommonSession session)
    {
        if (Actor(session) is not { } body)
            return;

        // The first registered box carried, the one the panel shows.
        foreach (var item in Carried(body))
        {
            if (!TryComp<SafetyDepositBoxComponent>(item, out var box) || box.BoxId == null)
                continue;

            _boxes.RemoteDeposit(body, item);
            return;
        }

        Tell(body, Loc.GetString("safety-deposit-console-error-no-box-in-slot"));
    }

    public void TakeBox(ICommonSession session, Guid box)
    {
        if (Actor(session) is { } body)
            _boxes.RemoteWithdraw(body, box);
    }

    public void ReclaimBox(ICommonSession session, Guid box)
    {
        if (Actor(session) is { } body)
            _boxes.RemoteReclaim(body, box);
    }

    /// <summary>
    /// An empty cryo pod to leave through: a free one on Caelestinus Central first, otherwise the free pod nearest the
    /// body, on its own map before any other.
    /// </summary>
    private EntityUid? FindCryoPod(EntityUid body)
    {
        var from = _transform.GetMapCoordinates(body);
        EntityUid? nearest = null;
        var nearestDistance = float.MaxValue;
        var nearestSameMap = false;

        var query = EntityQueryEnumerator<CryoSleepComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var cryo, out var xform))
        {
            if (cryo.BodyContainer.ContainedEntity != null)
                continue;

            if (xform.GridUid is { } grid
                && TryComp<BecomesStationComponent>(grid, out var station)
                && station.Id == CaelestinusStation)
            {
                return uid;
            }

            var at = _transform.GetMapCoordinates(uid, xform);
            var sameMap = at.MapId == from.MapId;
            var distance = sameMap ? (at.Position - from.Position).LengthSquared() : float.MaxValue;
            if (nearest != null && (nearestSameMap && !sameMap || sameMap == nearestSameMap && distance >= nearestDistance))
                continue;

            nearest = uid;
            nearestDistance = distance;
            nearestSameMap = sameMap;
        }

        return nearest;
    }

    /// <summary>Puts the player's character into cryo sleep at once, the way a pod stores a body.</summary>
    public void Cryo(ICommonSession session)
    {
        if (Actor(session) is not { } body)
            return;

        if (!TryComp<MobStateComponent>(body, out var mob) || !_mobState.IsAlive(body, mob))
        {
            Tell(body, Loc.GetString("wg-shift-end-cryo-not-alive"));
            return;
        }

        if (_shipyard.FoundOrganics(body, GetEntityQuery<MobStateComponent>(), GetEntityQuery<TransformComponent>(), wgStoring: true) is { } passenger)
        {
            Tell(body, Loc.GetString("wg-shift-end-cryo-passenger", ("name", passenger)));
            return;
        }

        if (FindCryoPod(body) is not { } pod || !TryComp<CryoSleepComponent>(pod, out var cryo))
        {
            Tell(body, Loc.GetString("wg-shift-end-cryo-no-pod"));
            return;
        }

        if (_containers.TryGetContainingContainer(body, out var container))
            _containers.Remove(body, container, force: true);

        if (!_containers.Insert(body, cryo.BodyContainer))
        {
            Tell(body, Loc.GetString("wg-shift-end-cryo-no-pod"));
            return;
        }

        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(body):actor} went to cryo from the shift-end panel");
        if (_open.TryGetValue(session, out var eui))
            eui.Close();

        _cryo.CryoStoreBody(body, pod);
    }
}
