using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server._WG.Rests;
using Content.Shared._WG.BankLedger;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._WG.TrenchWar;

/// <summary>
/// A field telephone: a survey logger used on it is paid into the caller's account, though the caller never leaves.
/// </summary>
[RegisterComponent]
public sealed partial class WGTrenchTelephoneComponent : Component
{
    [DataField]
    public SoundSpecifier? Ring = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
}

/// <summary>Sells what a survey logger holds over a field telephone.</summary>
public sealed partial class WGTrenchTelephoneSystem : EntitySystem
{
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGSurveyLoggerSystem _loggers = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGTrenchTelephoneComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<WGTrenchTelephoneComponent, InteractHandEvent>(OnInteractHand);
    }

    private void OnInteractHand(Entity<WGTrenchTelephoneComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("wg-trench-telephone-idle"), ent, args.User);
    }

    private void OnInteractUsing(Entity<WGTrenchTelephoneComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<WGSurveyLoggerComponent>(args.Used, out var logger))
            return;

        args.Handled = true;
        if (_loggers.Worth(logger) <= 0f)
        {
            _popup.PopupEntity(Loc.GetString("wg-trench-telephone-nothing"), ent, args.User);
            return;
        }

        // Paid first, emptied after: a caller with no account keeps the survey.
        var worth = (int) _loggers.Worth(logger);
        using var ledgerReason = EntityManager.System<WGBankLedgerSystem>().Reason(WGBankLedgerKind.Sale, Loc.GetString("wg-bank-ledger-note-survey"));
        if (!_bank.TryBankDeposit(args.User, worth))
        {
            _popup.PopupEntity(Loc.GetString("wg-trench-telephone-no-account"), ent, args.User);
            return;
        }

        _loggers.Cash((args.Used, logger));
        _audio.PlayPvs(ent.Comp.Ring, ent);
        _popup.PopupEntity(Loc.GetString("wg-trench-telephone-paid", ("amount", worth)), ent, args.User, PopupType.Large);
    }
}
