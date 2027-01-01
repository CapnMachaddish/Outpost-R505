using Content.Server._NF.Bank;
using Content.Server._NF.Medical.Components;
using Content.Server._WG.BankLedger;
using Content.Server.Radio.EntitySystems;
using Content.Server.Station.Systems;
using Content.Server.Storage.Components;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._WG.BankLedger;
using Content.Shared.Popups;
using Content.Shared.Salvage.Fulton;
using Content.Shared.Storage.Components;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.MedicalPods;

/// <summary>
/// The recall button on emergency medical pods. The pod goes up like a fulton and lands at a station's medical pod pad.
/// Only a medic can open it there, and that pays whoever sent it in.
/// </summary>
public sealed partial class WGPodRecallSystem : EntitySystem
{
    /// <summary>How close to a landing place a waiting pod counts as standing on it.</summary>
    private const float SlotRadius = 0.6f;

    /// <summary>A fulton sets its load down up to 1.5 tiles from its beacon.</summary>
    private const float LandingRadius = 2f;

    [Dependency] private BankSystem _bank = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationSystem _station = default!;

    private TimeSpan _nextTick;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGPodRecallComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGRecalledPodComponent, StorageOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<WGRecalledPodComponent, StorageAfterOpenEvent>(OnOpened);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextTick)
            return;

        _nextTick = _timing.CurTime + TimeSpan.FromSeconds(1);

        // Only pods somebody has sent in are walked.
        var query = EntityQueryEnumerator<WGRecalledPodComponent>();
        while (query.MoveNext(out var uid, out var pod))
        {
            if (!pod.Arrived && !HasComp<FultonedComponent>(uid))
                Land((uid, pod));
        }
    }

    private void OnGetVerbs(Entity<WGPodRecallComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || HasComp<WGRecalledPodComponent>(ent) ||
            GetPatient(ent) == null)
            return;

        var user = args.User;
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString("wg-pod-recall-verb"),
            Message = Loc.GetString("wg-pod-recall-verb-message"),
            Act = () => TryRecall(ent, user),
        });
    }

    /// <summary>Starts a pod's lift to a pad, with <paramref name="user"/> down as its finder.</summary>
    public bool TryRecall(Entity<WGPodRecallComponent> ent, EntityUid user)
    {
        if (HasComp<WGRecalledPodComponent>(ent) || HasComp<FultonedComponent>(ent) || GetPatient(ent) is not { } patient)
            return false;

        if (HasComp<WGPodPatientClaimedComponent>(patient))
        {
            _popup.PopupEntity(Loc.GetString("wg-pod-recall-claimed"), ent, user);
            return false;
        }

        if (FindPad() is not { } pad)
        {
            _popup.PopupEntity(Loc.GetString("wg-pod-recall-no-pad"), ent, user);
            return false;
        }

        // Closer than this the finder rescued nobody: the medbay is a walk away.
        if (_transform.InRange(Transform(ent).Coordinates, Transform(pad).Coordinates, pad.Comp.MinDistance))
        {
            _popup.PopupEntity(Loc.GetString("wg-pod-recall-too-close"), ent, user);
            return false;
        }

        // A pod bolted down on somebody's ship is theirs. Unanchoring it by hand works as it always has.
        var xform = Transform(ent);
        if (xform.Anchored && HasComp<ShuttleDeedComponent>(xform.GridUid))
        {
            _popup.PopupEntity(Loc.GetString("wg-pod-recall-bolted"), ent, user);
            return false;
        }

        // Wrecks have their pods bolted down.
        _transform.Unanchor(ent);

        var lift = AddComp<FultonedComponent>(ent);
        lift.Beacon = pad;
        lift.FultonDuration = ent.Comp.Delay;
        lift.NextFulton = _timing.CurTime + ent.Comp.Delay;
        Dirty(ent, lift);

        var recalled = AddComp<WGRecalledPodComponent>(ent);
        recalled.Finder = user;
        recalled.Pad = pad;
        recalled.Patient = patient;
        recalled.Fee = (int) (Comp<MedicalBountyComponent>(patient).MaxBountyValue * pad.Comp.FinderShare);

        _popup.PopupEntity(Loc.GetString("wg-pod-recall-started", ("seconds", (int) ent.Comp.Delay.TotalSeconds),
            ("fee", BankSystemExtensions.ToSpesoString(recalled.Fee))), ent, user, PopupType.Medium);
        return true;
    }

    /// <summary>The bounty patient in a closed pod.</summary>
    private EntityUid? GetPatient(EntityUid pod)
    {
        if (!TryComp<EntityStorageComponent>(pod, out var storage) || storage.Open)
            return null;

        foreach (var inside in storage.Contents.ContainedEntities)
        {
            if (HasComp<MedicalBountyComponent>(inside))
                return inside;
        }

        return null;
    }

    /// <summary>A pad on a station. A copy of the map used for something else has none.</summary>
    private Entity<WGPodRecallPadComponent>? FindPad()
    {
        var query = EntityQueryEnumerator<WGPodRecallPadComponent>();
        while (query.MoveNext(out var uid, out var pad))
        {
            if (_station.GetOwningStation(uid) != null)
                return (uid, pad);
        }

        return null;
    }

    /// <summary>Settles a pod whose lift is over: onto the pad, or back to an ordinary pod if it was stopped.</summary>
    private void Land(Entity<WGRecalledPodComponent> ent)
    {
        if (!TryComp<WGPodRecallPadComponent>(ent.Comp.Pad, out var pad) ||
            !_transform.InRange(Transform(ent).Coordinates, Transform(ent.Comp.Pad).Coordinates, LandingRadius) ||
            GetPatient(ent) != ent.Comp.Patient)
        {
            RemCompDeferred<WGRecalledPodComponent>(ent);
            return;
        }

        _transform.SetCoordinates(ent, FreeSlot((ent.Comp.Pad, pad)));
        ent.Comp.Arrived = true;
        _radio.SendRadioMessage(ent.Comp.Pad, Loc.GetString("wg-pod-recall-arrived"), pad.Channel, ent.Comp.Pad);
    }

    private EntityCoordinates FreeSlot(Entity<WGPodRecallPadComponent> pad)
    {
        var at = Transform(pad).Coordinates;
        foreach (var slot in pad.Comp.Slots)
        {
            var place = at.Offset(slot);
            var taken = false;
            var query = EntityQueryEnumerator<WGRecalledPodComponent, TransformComponent>();
            while (query.MoveNext(out _, out var waiting, out var xform))
            {
                taken |= waiting.Arrived && _transform.InRange(xform.Coordinates, place, SlotRadius);
            }

            if (!taken)
                return place;
        }

        return at;
    }

    private void OnOpenAttempt(Entity<WGRecalledPodComponent> ent, ref StorageOpenAttemptEvent args)
    {
        if (!ent.Comp.Arrived || args.Cancelled)
            return;

        // Every medical job, on a ship or a station, comes with surgical training.
        if (!HasComp<SurgerySpeedModifierComponent>(args.User))
        {
            args.Cancelled = true;
            if (!args.Silent)
                _popup.PopupEntity(Loc.GetString("wg-pod-recall-medics-only"), ent, args.User);
            return;
        }

        if (args.Silent)
            return;

        ent.Comp.Medic = args.User;
        ent.Comp.OpenedAt = _timing.CurTick;
    }

    private void OnOpened(Entity<WGRecalledPodComponent> ent, ref StorageAfterOpenEvent args)
    {
        // Broken or cut open: nobody claimed the patient.
        if (!ent.Comp.Arrived || ent.Comp.Medic is not { } medic || ent.Comp.OpenedAt != _timing.CurTick)
            return;

        var (finder, fee) = (ent.Comp.Finder, ent.Comp.Fee);

        // The component still hears events until the tick ends, and the pod can be opened again in it.
        ent.Comp.Fee = 0;
        ent.Comp.Medic = null;
        if (!TerminatingOrDeleted(ent.Comp.Patient))
            EnsureComp<WGPodPatientClaimedComponent>(ent.Comp.Patient);
        RemCompDeferred<WGRecalledPodComponent>(ent);

        // A medic who opens a pod they sent in themselves has the bounty.
        using var ledgerReason = EntityManager.System<WGBankLedgerSystem>().Reason(WGBankLedgerKind.Reward, Loc.GetString("wg-bank-ledger-note-pod-recall"));
        if (fee <= 0 || finder == medic || TerminatingOrDeleted(finder) || !_bank.TryBankDeposit(finder, fee))
            return;

        _popup.PopupEntity(Loc.GetString("wg-pod-recall-paid", ("fee", BankSystemExtensions.ToSpesoString(fee))),
            finder, finder, PopupType.Large);
    }
}
