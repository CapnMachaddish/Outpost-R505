using Content.Shared._Mono.Economy;
using Content.Shared._Mono.Economy.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Shared._WG.AdBeacon;

/// <summary>Adds deposited cash to what a beacon already holds, up to its limit.</summary>
public sealed partial class WGAdBeaconCashSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private SharedCreditReceiverSystem _cash = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStackSystem _stacks = default!;

    public override void Initialize()
    {
        base.Initialize();

        // The slot would swap the old cash out instead of adding to it.
        SubscribeLocalEvent<WGAdBeaconComponent, InteractUsingEvent>(OnInteractUsing, before: [typeof(ItemSlotsSystem)]);
        SubscribeLocalEvent<WGAdBeaconComponent, ItemSlotInsertAttemptEvent>(OnInsertAttempt);
    }

    /// <summary>The thalers in a beacon, right on the client too.</summary>
    public int GetCash(EntityUid beacon)
    {
        // The client can work out the receiver's own balance before a new stack's count arrives.
        return _cash.TryGetCash(beacon, out var held, out _) ? _stacks.GetCount(held.Value) : 0;
    }

    private void OnInteractUsing(EntityUid uid, WGAdBeaconComponent beacon, InteractUsingEvent args)
    {
        if (args.Handled ||
            !TryComp<CreditReceiverComponent>(uid, out var receiver) ||
            !TryComp<StackComponent>(args.Used, out var stack) ||
            stack.StackTypeId != receiver.CurrencyStackType)
        {
            return;
        }

        args.Handled = true;

        // Stacks can't be split on the client.
        if (_net.IsServer)
            Deposit(uid, receiver.CashSlotName, (args.Used, stack), args.User);
    }

    private void Deposit(EntityUid beacon, string slot, Entity<StackComponent> cash, EntityUid user)
    {
        var limit = _cfg.GetCVar(WGAdBeaconCVars.MaxCash);
        var balance = _cash.GetCashBalance(beacon);
        var amount = Math.Min(cash.Comp.Count, limit - balance);
        if (amount <= 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-ad-beacon-popup-full"), beacon, user);
            return;
        }

        if (_stacks.Split(cash, amount, Transform(beacon).Coordinates, cash.Comp) is not { } deposit)
            return;

        if (_cash.TryGetCash(beacon, out var held, out _))
        {
            Del(held.Value);
            _stacks.SetCount(deposit, amount + balance);
        }

        _slots.TryInsert(beacon, slot, deposit, user);
    }

    private void OnInsertAttempt(Entity<WGAdBeaconComponent> beacon, ref ItemSlotInsertAttemptEvent args)
    {
        // Counterfeits pass the slot's whitelist, but a beacon can't count, spend or add to them.
        if (!TryComp<CreditReceiverComponent>(beacon, out var receiver) ||
            !TryComp<StackComponent>(args.Item, out var stack) ||
            stack.StackTypeId != receiver.CurrencyStackType ||
            stack.Count > _cfg.GetCVar(WGAdBeaconCVars.MaxCash))
        {
            args.Cancelled = true;
        }
    }
}
