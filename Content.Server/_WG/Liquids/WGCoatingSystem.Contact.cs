using Content.Server._Shitmed.Medical.Surgery;
using Content.Server._WG.Wolfmed.Gore;
using Content.Server.Body.Components;
using Content.Server.Carrying;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._WG.Liquids;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Pulling.Events;

namespace Content.Server._WG.Liquids;

public sealed partial class WGCoatingSystem
{
    [Dependency] private WolfmedGoreSystem _gore = default!;

    private void InitializeContact()
    {
        SubscribeLocalEvent<MobStateComponent, PullStartedMessage>(OnPull);
        SubscribeLocalEvent<BeingCarriedComponent, ComponentStartup>(OnCarry);
        // The surgery system owns the step subscription. Inspect the incision before a closing step removes it.
        SubscribeLocalEvent<MetaDataComponent, SurgeryStepEvent>(OnSurgery, before: new[] { typeof(SurgerySystem) });
    }

    private EntityUid Hands(EntityUid user) =>
        _inventory.TryGetSlotEntity(user, "gloves", out var gloves) ? gloves.Value : user;

    private void OnPull(Entity<MobStateComponent> ent, ref PullStartedMessage args)
    {
        if (ent.Owner == args.PulledUid && HasComp<MobStateComponent>(args.PullerUid))
            BloodContact(ent, Hands(args.PullerUid), 0.12f);
    }

    private void OnCarry(Entity<BeingCarriedComponent> ent, ref ComponentStartup args)
    {
        // Carrying parents the casualty before adding the component and fills Carrier afterwards.
        var carrier = Transform(ent).ParentUid;
        if (HasComp<MobStateComponent>(carrier))
            BloodContact(ent, carrier, 0.25f);
    }

    private void OnSurgery(Entity<MetaDataComponent> step, ref SurgeryStepEvent args)
    {
        if (!HasComp<MobStateComponent>(args.User) || !TryComp<SurgeryStepComponent>(step, out var operation) ||
            !HasComp<IncisionOpenComponent>(args.Part) && operation.Add?.ContainsKey("IncisionOpen") != true)
            return;

        BloodContact(args.Body, Hands(args.User), 0.1f, incision: true);
    }

    /// <summary>Open wounds supply fresh blood. Otherwise only transfer what is still wet on the exposed layer.</summary>
    private void BloodContact(EntityUid body, EntityUid target, float amount, bool incision = false)
    {
        if (body == target || TerminatingOrDeleted(body) || TerminatingOrDeleted(target))
            return;

        if (TryComp<BloodstreamComponent>(body, out var blood) && (incision || blood.BleedAmount > 0) &&
            _gore.GetBloodColor(body) is { } color)
        {
            Stain(target, color, WGFinish.Blood, amount);
            return;
        }

        var source = Surface(body);
        if (TryComp<WGCoatingComponent>(source, out var coat) && coat.Own.Finish == WGFinish.Blood)
            TransferMark(body, source, target, coat, amount);
    }

    /// <summary>Contact conserves coverage and never resets the drying clock on a transferred drop.</summary>
    private void TransferMark(EntityUid owner, EntityUid source, EntityUid target, WGCoatingComponent coat, float fraction)
    {
        var mark = coat.Own;
        if (source == Surface(target) || mark.Coverage < 0.1f || mark.WetUntil <= _time.CurTime)
            return;

        var transfer = mark.Coverage * fraction;
        if (mark.Finish == WGFinish.Blood)
            transfer *= mark.Freshness(_time.CurTime);
        if (transfer < 0.01f)
            return;

        Deposit(target, mark.Tint, mark.Finish, transfer, coat.Reagent, mark.WetUntil);
        NoteTransfer(target, coat, transfer / mark.Coverage);
        WashStain(owner, source, transfer);
    }
}
