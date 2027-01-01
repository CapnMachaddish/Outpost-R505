using System.Linq;
using System.Threading.Tasks;
using Content.Server.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared._Goobstation.Flashbang;
using Content.Shared._NF.Bank.Components;
using Content.Server._WG.Augments;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.BioAugments;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.BioAugments;

/// <summary>One emergency dose of mutagen suppressant.</summary>
[RegisterComponent]
public sealed partial class WGBioSuppressantComponent : Component
{
}

/// <summary>The character’s mutations, shared metabolism and live effects.</summary>
[RegisterComponent]
public sealed partial class WGBioHostComponent : Component
{
    public WGBioReserve Reserve = new();
    public int BleedRemainder;
    public readonly Dictionary<string, EntityUid> Actions = new();
    /// <summary>Deadline of the live form, never part of saved DNA.</summary>
    public TimeSpan MoltUntil;
    /// <summary>Temporary action available only during the hunt.</summary>
    public EntityUid? Pounce;
    /// <summary>Living blade attached to a hand until retracted or starved.</summary>
    public EntityUid? ArmBlade;
    public TimeSpan NextBladeTick;
    public TimeSpan SurgeUntil;
    public EntityUid? SurgeVisual;
    public TimeSpan SenseUntil;
    public TimeSpan NextSense;
    public bool Sleeping;
    public TimeSpan NextTick;
    public float Shell;
    public Component? Night;
    public Component? Thermal;
}

/// <summary>Maintains genetic adaptations and handles physical doses.</summary>
public sealed partial class WGBioAugmentSystem : EntitySystem
{
    [Dependency] private WGAugmentSystem _hardware = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _time = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBioSuppressantComponent, UseInHandEvent>(OnUse);
        SubscribeLocalEvent<WGBioSuppressantComponent, AfterInteractEvent>(OnInject);
        SubscribeLocalEvent<SolutionContainerManagerComponent, BeforeRangedInteractEvent>(OnDeposit);
        SubscribeLocalEvent<BankATMComponent, WGWithdrawChemicalMessage>(OnWithdrawChemical);
        SubscribeLocalEvent<BloodstreamComponent, SolutionContainerChangedEvent>(OnBloodChanged);
        SubscribeLocalEvent<WGSerumMedipenComponent, WGHyposprayInjectedEvent>(OnSerumInjected);
        SubscribeLocalEvent<WGBioHostComponent, WGBloodLostEvent>(OnBloodLost);
        SubscribeLocalEvent<WGBioExposureComponent, FlashDurationMultiplierEvent>(OnExposureFlash);
        SubscribeLocalEvent<WGBioHostComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<WGBioHostComponent, EntityUnpausedEvent>(OnUnpaused);
        InitializeEffects();
        InitializeAbilities();
    }

    private void OnExamine(Entity<WGBioHostComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;
        args.PushMarkup(Loc.GetString(MutationRemark(ent.Comp.Reserve)));
        if (TryComp<WGChimeraAppearanceComponent>(ent, out var appearance))
        {
            args.PushMarkup(Loc.GetString(appearance.Tier switch
            {
                1 => "wg-chimera-veins",
                2 => "wg-chimera-chitin",
                _ => "wg-chimera-growths",
            }));
        }
        if (ent.Comp.Reserve is { Fuel: 0, DormantTicks: 0 })
            args.PushMarkup(Loc.GetString("wg-bio-symptoms"));
    }

    private static readonly string Goo = WGBankedChemical.BlackGoo.Reagent;

    private static bool Pure(Solution solution, WGBankedChemical chemical) =>
        solution.Volume > 0 && solution.Volume == solution.GetTotalPrototypeQuantity(chemical.Reagent)
        && solution.GetPurity(chemical.Reagent) >= Solution.StandardPurityThreshold;

    /// <summary>Describe cumulative genetic changes without revealing individual powers to an examiner.</summary>
    internal static string MutationRemark(WGBioReserve state) => state.Stages.Values.Sum() switch
    {
        <= 3 => "wg-bio-remark-slight",
        <= 8 => "wg-bio-remark-moderate",
        <= 17 => "wg-bio-remark-heavy",
        _ => "wg-bio-remark-extreme",
    };

    /// <summary>Deposit whole units of a single banked reagent and leave excess in the vessel.</summary>
    private void OnDeposit(Entity<SolutionContainerManagerComponent> ent, ref BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target
            || !TryComp<BankATMComponent>(target, out var atm) || EntityManager.IsQueuedForDeletion(ent))
            return;

        if (!_solutions.TryGetDrainableSolution(ent.Owner, out var source, out var solution)
            && !_solutions.TryGetDrawableSolution(ent.Owner, out source, out solution)
            && !(TryComp<InjectorComponent>(ent, out var syringe)
                 && _solutions.TryGetSolution(ent.Owner, syringe.SolutionName, out source, out solution)))
            return;
        var chemical = WGBankedChemical.All.FirstOrDefault(c => solution.GetTotalPrototypeQuantity(c.Reagent) > 0);
        if (chemical == null)
            return;

        args.Handled = true;
        var amount = solution.Volume.Int();
        if (amount < 1 || !Pure(solution, chemical))
        {
            _popup.PopupEntity(Loc.GetString("wg-bio-deposit-impure"), target, args.User);
            return;
        }
        if (atm.CashSlot.Locked || !_power.IsPowered(target) || !_mobs.IsAlive(args.User)
            || _hardware.FindBioAccount(args.User) is not { } account)
        {
            _popup.PopupEntity(Loc.GetString("wg-bio-deposit-failed"), target, args.User);
            return;
        }

        var accepted = Math.Min(amount, WGBioOrder.BankCapacity - chemical.Balance(account.Profile));
        if (accepted == 0)
        {
            _popup.PopupEntity(Loc.GetString("wg-bio-bank-full", ("chemical", Loc.GetString(chemical.Name)), ("cap", WGBioOrder.BankCapacity)), target, args.User);
            return;
        }

        _ = DepositChemical(source.Value, chemical, accepted, args.User, target, account);
    }

    /// <summary>Hold the actual solution during the write so it cannot be spent twice.</summary>
    internal async Task<bool> DepositChemical(Entity<SolutionComponent> source, WGBankedChemical chemical,
        int amount, EntityUid user, EntityUid atm, WGAugmentSystem.BioAccount account)
    {
        if (amount <= 0 || amount > source.Comp.Solution.Volume || !Pure(source.Comp.Solution, chemical))
            return false;

        var location = _transform.GetMapCoordinates(atm);
        var held = _solutions.SplitSolution(source, amount);
        var committed = false;
        try
        {
            committed = await _hardware.ChangeChemicalBalance(account, chemical, amount);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to bank {chemical.Reagent} for {account.Session.UserId}: {e}");
        }

        if (!committed)
        {
            // The original vessel may have been destroyed, refilled or contaminated meanwhile.
            if (TerminatingOrDeleted(source.Owner) || source.Comp.Solution.Volume > 0 && !Pure(source.Comp.Solution, chemical)
                || !_solutions.TryAddSolution(source, held))
            {
                while (held.Volume > 0)
                {
                    var beaker = Spawn("Beaker", location);
                    if (!_solutions.TryGetDrainableSolution(beaker, out var container, out var liquid) || liquid.AvailableVolume <= 0)
                        throw new InvalidOperationException("Chemical refund requires a drainable beaker.");
                    _solutions.TryAddSolution(container.Value, held.SplitSolution(liquid.AvailableVolume));
                }
            }

            if (Exists(atm) && Exists(user))
                _popup.PopupEntity(Loc.GetString("wg-bio-deposit-refunded"), atm, user);
            return false;
        }

        _hardware.RefreshChemicals(account);
        if (Exists(atm) && Exists(user))
            _popup.PopupEntity(Loc.GetString("wg-bio-deposited", ("amount", amount),
                ("chemical", Loc.GetString(chemical.Name)), ("total", chemical.Balance(account.Profile) + amount), ("cap", WGBioOrder.BankCapacity)), atm, user);
        return true;
    }

    private void OnUse(Entity<WGBioSuppressantComponent> ent, ref UseInHandEvent args)
    {
        if (!args.Handled)
            args.Handled = Suppress(ent, args.User);
    }

    private void OnInject(Entity<WGBioSuppressantComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Handled && args.CanReach && args.Target is { } patient
            && HasComp<WGBioHostComponent>(patient) && (patient == args.User || _mobs.IsCritical(patient)))
            args.Handled = Suppress(ent, patient);
    }

    /// <summary>Pause bioaugments without consuming a second dose during dormancy.</summary>
    private bool Suppress(Entity<WGBioSuppressantComponent> dose, EntityUid patient)
    {
        if (!TryComp<WGBioHostComponent>(patient, out var host) || host.Sleeping || _mobs.IsDead(patient)
            || host.Reserve.Stages.Count == 0 || host.Reserve.DormantTicks > 0 || EntityManager.IsQueuedForDeletion(dose))
            return false;

        host.Reserve.DormantTicks = WGBioReserve.SuppressionTicks;
        host.NextTick = _time.CurTime + Interval;
        QueueDel(dose);
        Refresh(patient, host);
        _popup.PopupEntity(host.Reserve.Status(_proto, Comp<WGBioStatusComponent>(patient).Rate), patient, patient);
        return true;
    }

    /// <summary>Paused hosts skip Update, so shift their timers or the cryo map would replay every missed upkeep tick.</summary>
    private void OnUnpaused(Entity<WGBioHostComponent> ent, ref EntityUnpausedEvent args)
    {
        var host = ent.Comp;
        host.NextTick += args.PausedTime;
        host.NextBladeTick += args.PausedTime;
        host.NextSense += args.PausedTime;
        // Zero means inactive for these deadlines.
        if (host.MoltUntil != TimeSpan.Zero)
            host.MoltUntil += args.PausedTime;
        if (host.SurgeUntil != TimeSpan.Zero)
            host.SurgeUntil += args.PausedTime;
        if (host.SenseUntil != TimeSpan.Zero)
            host.SenseUntil += args.PausedTime;
    }

    /// <summary>Restore the character’s DNA independently of its anatomy.</summary>
    internal void Restore(EntityUid uid, string stored, bool newRound = false)
    {
        var state = WGBioReserve.Read(stored, _proto, newRound);
        if (state.Stages.Count == 0)
            return;

        var host = EnsureComp<WGBioHostComponent>(uid);
        host.Reserve = state;
        host.BleedRemainder = 0;
        QueueDel(host.ArmBlade);
        host.ArmBlade = null;
        host.MoltUntil = TimeSpan.Zero;
        host.SurgeUntil = TimeSpan.Zero;
        GrantAbilities(uid, host);
        host.NextTick = _time.CurTime + Interval;
        RemComp<WGBioExposureComponent>(uid);
        Refresh(uid, host);
    }

    /// <summary>Persist only stages, excluding temporary grants and live metabolism.</summary>
    internal string CaptureDna(EntityUid uid) =>
        CompOrNull<WGBioTemporaryComponent>(uid)?.Original ?? CompOrNull<WGBioHostComponent>(uid)?.Reserve.PackDna() ?? "";

    internal void SetSleeping(EntityUid uid, bool sleeping)
    {
        if (!TryComp<WGBioHostComponent>(uid, out var host))
            return;

        host.Sleeping = sleeping;
        if (sleeping && (host.MoltUntil != TimeSpan.Zero || host.ArmBlade != null))
            Refresh(uid, host);
    }
}
