using System.Linq;
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.TradeGoods;
using Content.Server._WG.Underground;
using Content.Server.Storage.Components;
using Content.Shared._Crescent.Dispenser;
using Content.Shared._WG.RMCCore.Inventory;
using Content.Shared._WG.TradeGoods;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Shared.Containers;

namespace Content.Server._WG.Contracts;

/// <summary>Short shipment also takes sealed storage crates that cannot be carried like trade goods.</summary>
public sealed partial class WGContractSystem
{
    private void InitializeFence()
    {
        SubscribeLocalEvent<WGEncounterCargoLoadedEvent>(OnHaulerLoaded);
        SubscribeLocalEvent<WGHaulerCrateComponent, StorageAfterOpenEvent>((Entity<WGHaulerCrateComponent> ent, ref StorageAfterOpenEvent _) => ent.Comp.Broken = true);
        SubscribeLocalEvent<WGHaulerCrateComponent, EntInsertedIntoContainerMessage>((uid, seal, args) => seal.Broken = true);
        SubscribeLocalEvent<WGHaulerCrateComponent, EntRemovedFromContainerMessage>((uid, seal, args) => seal.Broken = true);
        SubscribeLocalEvent<WGHaulerCrateComponent, ExaminedEvent>(OnHaulerCrateExamined);
        SubscribeLocalEvent<WGHaulerCrateComponent, ShouldHandleVirtualItemInteractEvent>(RouteFenceClick);
        SubscribeLocalEvent<WGTradeOriginComponent, ShouldHandleVirtualItemInteractEvent>(RouteFenceClick);
        SubscribeLocalEvent<WGHaulerCrateComponent, BeforeRangedInteractEvent>(OnPulledStorage);
        SubscribeLocalEvent<WGTradeOriginComponent, BeforeRangedInteractEvent>(OnPulledTradeGood);
        SubscribeLocalEvent<DispenserComponent, GetVerbsEvent<AlternativeVerb>>(OnFenceVerbs);
    }

    /// <summary>Use the same routed cargo load as trade goods. Ordinary crates from other sources never qualify.</summary>
    private void OnHaulerLoaded(ref WGEncounterCargoLoadedEvent args)
    {
        if (TryComp<WGEncounterComponent>(args.Encounter, out var run) && run.Stops.Count > 0
            && !HasComp<WGTradeOriginComponent>(args.Crate)
            && TryComp<EntityStorageComponent>(args.Crate, out var storage) && !storage.Open)
            EnsureComp<WGHaulerCrateComponent>(args.Crate);
    }

    private void OnHaulerCrateExamined(Entity<WGHaulerCrateComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushText(Loc.GetString(ent.Comp.Broken ? "wg-hollow-seal-broken" : "wg-hollow-seal-intact"));
    }

    /// <summary>A pull occupies a virtual hand which normally swallows the click before the dispenser sees it.</summary>
    private void RouteFenceClick<T>(Entity<T> ent, ref ShouldHandleVirtualItemInteractEvent args) where T : IComponent
    {
        if (args.Event.CanReach && args.Event.Target is { } chute && HasComp<DispenserComponent>(chute)
            && CompOrNull<PullerComponent>(args.Event.User)?.Pulling == ent.Owner)
            args.Handle = true;
    }

    private void OnPulledStorage(Entity<WGHaulerCrateComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (!args.Handled && args.CanReach && args.Target is { } chute && TryFenceStorage(chute, args.User, ent.Owner))
            args.Handled = true;
    }

    /// <summary>Use the normal dispenser quote, seal check, payment and sale event for a pulled trade good.</summary>
    private void OnPulledTradeGood(Entity<WGTradeOriginComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } chute || ent.Comp.Run == null
            || CompOrNull<PullerComponent>(args.User)?.Pulling != ent.Owner || !HasComp<DispenserComponent>(chute)
            || HolderOf(args.User) is not { } who || FreightJob(who, ent.Owner) is not { } job
            || !AtFence(chute, job) || !_interaction.InRangeUnobstructed(ent.Owner, chute, 2.5f, popup: false))
            return;

        var sale = new InteractUsingEvent(args.User, ent.Owner, chute, args.ClickLocation);
        RaiseLocalEvent(chute, sale);
        args.Handled = sale.Handled;
    }

    private bool AtFence(EntityUid chute, WGContract? job) =>
        _market.IsSealedOnly(chute) || job?.DeadDrop is { } drop && drop.Chute == chute && DropOpen(drop);

    private void OnFenceVerbs(Entity<DispenserComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        OnCashOutVerb(ent, ref args);
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || CompOrNull<PullerComponent>(user)?.Pulling is not { } crate
            || StorageJob(ent, user, crate) == null)
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-hollow-fence-verb"),
            Act = () => TryFenceStorage(ent, user, crate),
        });
    }

    /// <summary>Check the actual pulled crate and handoff again when a verb is clicked.</summary>
    private WGContract? StorageJob(EntityUid chute, EntityUid user, EntityUid crate)
    {
        if (CompOrNull<WGHaulerCrateComponent>(crate) is not { Broken: false }
            || TerminatingOrDeleted(crate) || EntityManager.IsQueuedForDeletion(crate)
            || CompOrNull<PullerComponent>(user)?.Pulling != crate
            || !TryComp<EntityStorageComponent>(crate, out var storage) || storage.Open
            || storage.Contents.ContainedEntities.Any(i => HasComp<MobStateComponent>(i) || HasComp<MindContainerComponent>(i))
            || !TryComp<DispenserComponent>(chute, out var dispenser) || dispenser.Dispensing
            || HolderOf(user) is not { } who || FreightJob(who, crate) is not { } job
            || job.Prototype != "WGContractHollowManifest"
            || !AtFence(chute, job)
            || !_interaction.InRangeUnobstructed(user, chute, 2.5f, popup: false)
            || !_interaction.InRangeUnobstructed(crate, chute, 2.5f, popup: false)
            || _market.Refusal(chute, crate, user) != null)
            return null;

        return job;
    }

    /// <summary>Rook pays the full share for storage freight. It has no market price or stock entry.</summary>
    private bool TryFenceStorage(EntityUid chute, EntityUid user, EntityUid crate)
    {
        if (StorageJob(chute, user, crate) is not { } job || Transform(chute).GridUid is not { } grid
            || MetaData(crate).EntityPrototype is not { } proto)
            return false;

        QueueDel(crate);
        RecordFenceSale(new WGTradeSaleEvent(grid, chute, proto.ID, 0, user, null, crate), job, HolderOf(user));
        return true;
    }
}
