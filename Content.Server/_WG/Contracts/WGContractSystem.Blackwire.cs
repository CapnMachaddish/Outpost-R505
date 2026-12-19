using System.Linq;
using Content.Server.Power.EntitySystems;
using Content.Server._WG.Underground;
using Content.Shared._Mono.CCVar;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Traders;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Content.Shared.Verbs;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.Server._WG.Contracts;

/// <summary>One transferable token against a reserve on the victim's character account.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedCuffableSystem _cuffs = default!;

    private const string WireRecovery = "WGContractBlackwire";
    private readonly Dictionary<EntityUid, Wire> _wires = new();
    private readonly HashSet<NetUserId> _skimmed = new();

    private sealed class Wire(EntityUid token, WGContractHolder owner, int slot, bool persistent,
        int amount, HashSet<NetUserId> excluded, TimeSpan now)
    {
        public readonly EntityUid Token = token;
        public readonly WGContractHolder Owner = owner;
        public readonly int Slot = slot;
        public readonly bool Persistent = persistent;
        public readonly int Amount = amount;
        public readonly int Fee = (int) (amount * 15L / 100);
        public readonly HashSet<NetUserId> Excluded = excluded;
        public readonly TimeSpan Ready = now + TimeSpan.FromMinutes(2);
        public readonly TimeSpan Expires = now + TimeSpan.FromMinutes(15);
        public TimeSpan? Reversal;
        public TimeSpan NextPing = now;
        public MapCoordinates? Ping;
        public WGContract? Job;
        public bool Saving;
    }

    private void InitializeBlackwire()
    {
        SubscribeLocalEvent<WGBlackwireSkimmerComponent, UseInHandEvent>(OnSkimmerUsed);
        SubscribeLocalEvent<WGBlackwireSkimmerComponent, AfterInteractEvent>(OnScan);
        SubscribeLocalEvent<WGBlackwireSkimmerComponent, DoAfterAttemptEvent<WGSkimDoAfterEvent>>(CheckScanTarget);
        SubscribeLocalEvent<WGBlackwireSkimmerComponent, WGProcessScanDoAfterEvent>(OnProcessed);
        SubscribeLocalEvent<WGBlackwireSkimmerComponent, WGSkimDoAfterEvent>(OnSkim);
        SubscribeLocalEvent<WGBlackwireTokenComponent, WGLaunderDoAfterEvent>(OnLaunder);
        SubscribeLocalEvent<WGBlackwireTokenComponent, ExaminedEvent>(OnTokenExamined);
        SubscribeLocalEvent<BankATMComponent, GetVerbsEvent<AlternativeVerb>>(OnReversalVerb);
    }

    /// <summary>Only the part in each successive band is exposed. Whole credits round down.</summary>
    internal static int Skimmable(int balance)
    {
        if (balance <= 100_000)
            return 0;

        return (int) ((Math.Min(balance, 1_000_000) - 100_000) / 10
            + Math.Clamp(balance - 1_000_000, 0, 4_000_000) * 15L / 100
            + Math.Max(0, balance - 5_000_000) / 5);
    }

    private bool Account(EntityUid body, WGContractHolder who, out int slot, out int balance, out bool persistent)
    {
        slot = balance = 0;
        persistent = false;
        if (!_cfg.GetCVar(MonoCVars.DepositEnabled) || !_mobState.IsAlive(body)
            || HasComp<IronmanComponent>(body) || !HasComp<BankAccountComponent>(body)
            || !_players.TryGetSessionById(who.User, out var session) || session.AttachedEntity != body
            || session.Status != SessionStatus.InGame || _bank.ViperPaymentPending(who.User)
            || !_prefs.TryGetCachedPreferences(who.User, out var prefs)
            || prefs.SelectedCharacter is not HumanoidCharacterProfile profile || profile.Name != who.Character)
            return false;

        slot = prefs.SelectedCharacterIndex;
        balance = profile.BankBalance;
        persistent = session.Channel.AuthType.HasStaticUserId();
        return true;
    }

    /// <summary>Recheck both accounts and calculate the current exposure before issuing either kind of token.</summary>
    private bool CanSkim(EntityUid user, EntityUid owner, out WGBlackwireScan scan, out int amount)
    {
        scan = default;
        amount = 0;
        if (TerminatingOrDeleted(owner) || !IsIndependent(user)
            || HolderOf(user) is not { } reader || !Account(user, reader, out _, out _, out var thiefPersistent)
            || HolderOf(owner) is not { } who || reader.User == who.User
            || _skimmed.Contains(who.User) || _crews.CrewMembers(reader.User).Contains(who.User)
            || !Account(owner, who, out var slot, out var balance, out var persistent) || thiefPersistent != persistent)
            return false;

        scan = new WGBlackwireScan(reader, owner, who, slot, persistent);
        amount = Skimmable(balance - _bank.ViperHold(who.User, slot));
        return amount > 0;
    }

    private EntityUid? PdaOwner(EntityUid user, EntityUid pda)
    {
        if (!_hands.IsHolding(user, pda) || !TryComp<PdaComponent>(pda, out var device)
            || device.PdaOwner is not { } owner || TerminatingOrDeleted(owner)
            || !TryComp<IdCardOwnerComponent>(device.ContainedId, out var card)
            || HolderOf(owner) is not { } who || card.UserId != who.User)
            return null;

        return owner;
    }

    private bool Restrained(EntityUid body) =>
        TryComp<CuffableComponent>(body, out var cuffs) && _cuffs.IsCuffed((body, cuffs)) && _mobState.IsAlive(body);

    private void OnSkimmerUsed(Entity<WGBlackwireSkimmerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var mob = args.User;
        var pda = _hands.EnumerateHeld(mob).FirstOrDefault(uid => HasComp<PdaComponent>(uid));
        if (!pda.Valid || PdaOwner(mob, pda) is not { } owner || !CanSkim(mob, owner, out _, out _))
        {
            _popup.PopupEntity(Loc.GetString("wg-wire-denied"), mob, mob);
            return;
        }

        StartRead(ent, mob, pda, 30f);
    }

    private void OnScan(Entity<WGBlackwireSkimmerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || !HasComp<CuffableComponent>(target))
            return;

        args.Handled = true;
        if (!Restrained(target) || !CanSkim(args.User, target, out var scan, out _))
        {
            _popup.PopupEntity(Loc.GetString("wg-wire-scan-denied"), args.User, args.User);
            return;
        }

        if (StartRead(ent, args.User, target, 10f))
            Tell(scan.Victim, Loc.GetString("wg-wire-scanning"));
    }

    private bool StartRead(EntityUid tool, EntityUid user, EntityUid target, float seconds) =>
        _hands.GetActiveItem(user) == tool &&
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, seconds, new WGSkimDoAfterEvent(), tool, target, tool)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
            MultiplyDelay = false,
            DuplicateCondition = DuplicateConditions.SameTool,
            CancelDuplicate = false,
            AttemptFrequency = AttemptFrequency.EveryTick,
        });

    private void CheckScanTarget(Entity<WGBlackwireSkimmerComponent> ent, ref DoAfterAttemptEvent<WGSkimDoAfterEvent> args)
    {
        if (args.DoAfter.Args.Target is not { } target || (HasComp<PdaComponent>(target)
                ? !_hands.IsHolding(args.DoAfter.Args.User, target)
                : !Restrained(target)))
            args.Cancel();
    }

    private void OnSkim(Entity<WGBlackwireSkimmerComponent> ent, ref WGSkimDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || TerminatingOrDeleted(ent.Owner) || args.Target is not { } target)
            return;

        args.Handled = true;
        var mob = args.User;
        var pda = HasComp<PdaComponent>(target);
        var owner = pda ? PdaOwner(mob, target) : target;
        if (!_hands.IsHolding(mob, ent.Owner) || owner is not { } body || !pda && !Restrained(body)
            || !CanSkim(mob, body, out var scan, out var amount))
        {
            _popup.PopupEntity(Loc.GetString("wg-wire-denied"), mob, mob);
            return;
        }

        if (pda)
        {
            IssueToken(ent, mob, scan, amount);
            return;
        }

        // Processing needs the reader in hand, but no longer needs the victim nearby.
        if (!_doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, mob, 30f, new WGProcessScanDoAfterEvent(), ent, null, ent)
            {
                NeedHand = true,
                MultiplyDelay = false,
                DuplicateCondition = DuplicateConditions.SameTool,
                CancelDuplicate = false,
            }))
            return;

        ent.Comp.Scan = scan;
        Tell(scan.Thief, Loc.GetString("wg-wire-processing"));
        var at = _transform.GetMapCoordinates(body);
        var distress = Loc.GetString("wg-wire-distress", ("x", MathF.Round(at.X / 100f) * 100f),
            ("y", MathF.Round(at.Y / 100f) * 100f));
        foreach (var officer in Officers())
        {
            if (HolderOf(officer) is { } judge)
                Tell(judge, distress);
        }
    }

    private void OnProcessed(Entity<WGBlackwireSkimmerComponent> ent, ref WGProcessScanDoAfterEvent args)
    {
        if (args.Handled || ent.Comp.Scan is not { } scan)
            return;

        ent.Comp.Scan = null;
        if (args.Cancelled || TerminatingOrDeleted(ent.Owner))
            return;

        args.Handled = true;
        if (!_hands.IsHolding(args.User, ent.Owner)
            || !CanSkim(args.User, scan.Body, out var current, out var amount) || current != scan)
        {
            _popup.PopupEntity(Loc.GetString("wg-wire-scan-denied"), args.User, args.User);
            return;
        }

        IssueToken(ent, args.User, scan, amount);
    }

    /// <summary>Both reads compete for the same once-per-shift reserve and recovery contract.</summary>
    private void IssueToken(EntityUid ent, EntityUid mob, WGBlackwireScan scan, int amount)
    {
        var (thief, _, victim, slot, persistent) = scan;
        var token = SpawnAtPosition("WGBlackwireToken", Transform(mob).Coordinates);
        var excluded = _crews.CrewMembers(thief.User).Concat(_crews.CrewMembers(victim.User)).ToHashSet();
        var wire = new Wire(token, victim, slot, persistent, amount, excluded, _timing.CurTime);
        _wires.Add(token, wire);
        _skimmed.Add(victim.User);
        _bank.ChangeViperHold(victim.User, slot, amount);
        // Free the active hand before deferred deletion.
        _hands.TryDrop(mob, ent, checkActionBlocker: false, doDropInteraction: false);
        QueueDel(ent);
        _hands.PickupOrDrop(mob, token);
        TrackWire(wire, _timing.CurTime);
        _heat.Sold(mob, mob, Transform(mob).GridUid ?? mob, 1_000_000,
            "wg-wire-fraud", ("wg-hollow-heat", "wg-wire-warrant"), Math.Max(25000, amount));
        Tell(victim, Loc.GetString("wg-wire-alert", ("amount", amount)));
        Tell(thief, Loc.GetString("wg-wire-taken", ("amount", amount), ("net", amount - wire.Fee)));
        _adminLog.Add(LogType.Action, LogImpact.High,
            $"Blackwire {ToPrettyString(token)} reserved {amount} from {victim.User} slot {slot} for {ToPrettyString(mob):player}");
    }

    private bool Live(Wire wire) => !wire.Saving && !TerminatingOrDeleted(wire.Token)
        && _timing.CurTime < wire.Expires && (wire.Reversal == null || _timing.CurTime < wire.Reversal);

    private void OnReversalVerb(Entity<BankATMComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || HolderOf(user) is not { } who
            || !_skimmed.Contains(who.User) || !_wires.Values.Any(w => Current(w.Owner) == who && Live(w) && w.Reversal == null))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-wire-reverse"),
            Act = () => RequestReversal(ent.Owner, user),
        });
    }

    internal void RequestReversal(EntityUid atm, EntityUid user)
    {
        if (!HasComp<BankATMComponent>(atm) || !this.IsPowered(atm, EntityManager)
            || !_interaction.InRangeUnobstructed(user, atm, 2f, popup: false) || HolderOf(user) is not { } who
            || _wires.Values.FirstOrDefault(w => Current(w.Owner) == who && Live(w) && w.Reversal == null) is not { } wire)
            return;

        wire.Reversal = _timing.CurTime + TimeSpan.FromMinutes(5);
        Tell(who, Loc.GetString("wg-wire-reversing"));
    }

    private void OnTokenExamined(Entity<WGBlackwireTokenComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !_wires.TryGetValue(ent.Owner, out var wire))
            return;

        var now = _timing.CurTime;
        args.PushMarkup(Loc.GetString("wg-wire-examine", ("net", wire.Amount - wire.Fee),
            ("wait", Math.Max(0, (int) Math.Ceiling((wire.Ready - now).TotalSeconds))),
            ("left", Math.Max(0, (int) Math.Ceiling((wire.Expires - now).TotalSeconds)))));
    }
}
