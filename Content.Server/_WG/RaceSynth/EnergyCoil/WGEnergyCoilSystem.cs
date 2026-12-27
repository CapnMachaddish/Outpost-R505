using System.Linq;
using Content.Server._HL.Silicons.Synths.Battery;
using Content.Server._WG.Synthetics;
using Content.Server.Body.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.PowerCell;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.Modsuits.Systems;
using Content.Shared._WG.RaceSynth;
using Content.Shared._WG.RaceSynth.EnergyCoil;
using Content.Shared._WG.Synthetics;
using Content.Shared.Body.Events;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceSynth.EnergyCoil;

/// <summary>
/// The energy coil: filled at an APC (this file), given to batteries (.Give) and to machines with no power of their own
/// (.Feed). Charge is only ever moved: what the coil gains leaves an APC, and what it gives leaves the coil.
/// </summary>
public sealed partial class WGEnergyCoilSystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ModSuitSystem _modSuits = default!;
    [Dependency] private PowerCellSystem _powerCells = default!;
    [Dependency] private PowerNetSystem _powerNet = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SynthBatterySystem _cells = default!;
    [Dependency] private WGSynthReadySystem _ready = default!;
    [Dependency] private WoundSystem _wounds = default!;

    private static readonly ProtoId<DamageTypePrototype> Shock = "Shock";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGEnergyCoilComponent, OrganAddedToBodyEvent>(OnCoilAdded);
        SubscribeLocalEvent<WGEnergyCoilComponent, OrganRemovedFromBodyEvent>(OnCoilRemoved);

        SubscribeLocalEvent<WGCoilBodyComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGCoilBodyComponent, WGCoilFillDoAfterEvent>(OnFilled);
        SubscribeLocalEvent<WGCoilBodyComponent, EmpPulseEvent>(OnEmp);
        SubscribeLocalEvent<WGCoilBodyComponent, BeforeGibbedEvent>(OnGibbed);
        SubscribeLocalEvent<WGCoilBodyComponent, WGChassisPanelBuildEvent>(OnBuildPanel);

        SubscribeLocalEvent<WGCoilHotComponent, DamageModifyEvent>(OnDamage);
        SubscribeLocalEvent<WGCoilHotComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGCoilHotComponent, ComponentShutdown>(OnHotShutdown);

        InitializeGive();
        InitializeFeed();
    }

    #region Coil

    private void OnCoilAdded(Entity<WGEnergyCoilComponent> ent, ref OrganAddedToBodyEvent args)
    {
        if (!HasComp<WGSynthFrameComponent>(args.Part))
            return;

        EnsureComp<WGCoilBodyComponent>(args.Body).Coil = ent;
    }

    /// <summary>A coil never leaves a body with charge in it: what it held goes into the body, or is lost.</summary>
    private void OnCoilRemoved(Entity<WGEnergyCoilComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        if (TerminatingOrDeleted(args.OldBody) || !TryComp(args.OldBody, out WGCoilBodyComponent? body) || body.Coil != ent.Owner)
        {
            ent.Comp.Charge = 0f;
            return;
        }

        StopFeeding(args.OldBody);
        Dump((args.OldBody, body), ent);
        RemComp(args.OldBody, body);
    }

    /// <summary>The coil in a Synth's frame.</summary>
    public bool TryGetCoil(Entity<WGCoilBodyComponent> body, out Entity<WGEnergyCoilComponent> coil)
    {
        coil = default;
        if (!TryComp(body.Comp.Coil, out WGEnergyCoilComponent? comp) || CompOrNull<OrganComponent>(body.Comp.Coil)?.Body != body.Owner)
            return false;

        coil = (body.Comp.Coil, comp);
        return true;
    }

    /// <summary>Sets what the coil holds, and makes the body hum and glow, or stop, as it passes half.</summary>
    public void SetCharge(EntityUid body, Entity<WGEnergyCoilComponent> coil, float charge)
    {
        coil.Comp.Charge = Math.Clamp(charge, 0f, coil.Comp.MaxCharge);
        var hot = coil.Comp.Charge > coil.Comp.MaxCharge * coil.Comp.HotShare;
        if (hot == HasComp<WGCoilHotComponent>(body))
            return;

        if (!hot)
        {
            RemComp<WGCoilHotComponent>(body);
            return;
        }

        var state = AddComp<WGCoilHotComponent>(body);
        state.ShockMultiplier = coil.Comp.ShockMultiplier;
        state.Glow = SpawnAttachedTo(coil.Comp.Glow, new EntityCoordinates(body, default));
        _ready.Tell(body, "wg-coil-hot", PopupType.MediumCaution);
    }

    private void OnHotShutdown(Entity<WGCoilHotComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Glow is { } glow && !TerminatingOrDeleted(glow))
            QueueDel(glow);
    }

    /// <summary>Empties the coil into the body that carries it. A hot one stuns and shorts out limbs.</summary>
    private void Dump(Entity<WGCoilBodyComponent> body, Entity<WGEnergyCoilComponent> coil)
    {
        var hot = HasComp<WGCoilHotComponent>(body);
        SetCharge(body, coil, 0f);
        if (!hot)
            return;

        _popup.PopupEntity(Loc.GetString("wg-coil-dump", ("target", Identity.Entity(body, EntityManager))), body, PopupType.LargeCaution);
        _audio.PlayPvs(coil.Comp.FillSound, body);

        var limbs = _body.GetBodyChildren(body)
            .Where(part => WGChassisIsolationSystem.CanIsolate(part.Component))
            .Select(part => part.Id)
            .ToList();
        _random.Shuffle(limbs);
        foreach (var limb in limbs.Take(coil.Comp.DumpShorts))
            _wounds.CreateOrMergeWound(limb, WGChassisPanelSystem.ShortCircuitWound, FixedPoint2.New(coil.Comp.DumpShortSeverity));

        _stun.TryParalyze(body, coil.Comp.DumpStun, true);
    }

    private void OnEmp(Entity<WGCoilBodyComponent> ent, ref EmpPulseEvent args)
    {
        if (!TryGetCoil(ent, out var coil) || coil.Comp.Charge <= 0f)
            return;

        args.Affected = true;
        StopFeeding(ent);
        if (HasComp<WGCoilHotComponent>(ent))
            Dump(ent, coil);
        else
            SetCharge(ent, coil, coil.Comp.Charge - args.EnergyConsumption);
    }

    /// <summary>A body about to come apart has nothing left to dump the charge into.</summary>
    private void OnGibbed(Entity<WGCoilBodyComponent> ent, ref BeforeGibbedEvent args)
    {
        StopFeeding(ent);
        if (TryGetCoil(ent, out var coil))
            SetCharge(ent, coil, 0f);
    }

    private void OnDamage(Entity<WGCoilHotComponent> ent, ref DamageModifyEvent args)
    {
        var shock = args.Damage.DamageDict.GetValueOrDefault(Shock);
        if (shock <= FixedPoint2.Zero)
            return;

        var damage = new DamageSpecifier(args.Damage);
        damage.DamageDict[Shock] = shock * ent.Comp.ShockMultiplier;
        args.Damage = damage;
    }

    private void OnExamined(Entity<WGCoilHotComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-coil-examine-hot", ("target", Identity.Entity(ent, EntityManager))));
    }

    #endregion

    #region Verbs

    private void OnGetVerbs(Entity<WGCoilBodyComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !TryGetCoil(ent, out _))
            return;

        var target = args.Target;
        if (IsSource(target))
        {
            AddVerb(args, "wg-coil-verb-fill", "wg-coil-verb-fill-message", () => TryStartFill(ent, target));
            return;
        }

        if (IsDeadMachine(target))
            AddVerb(args, "wg-coil-verb-feed", "wg-coil-verb-feed-message", () => TryStartFeed(ent, target));

        if (TryFindBattery(target, out _))
            AddVerb(args, "wg-coil-verb-give", "wg-coil-verb-give-message", () => TryStartGive(ent, target));
    }

    private void AddVerb(GetVerbsEvent<InnateVerb> args, string text, string message, Action act)
    {
        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString(text),
            Message = Loc.GetString(message),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/smite.svg.192dpi.png")),
            Act = act,
        });
    }

    #endregion

    #region Filling

    private bool IsSource(EntityUid target) => HasComp<ApcComponent>(target);

    /// <summary>Starts to draw one pull from an APC. False, with the reason shown, when nothing would come.</summary>
    public bool TryStartFill(Entity<WGCoilBodyComponent> ent, EntityUid apc)
    {
        if (_ready.Refuses(ent) || !IsSource(apc) || !TryGetCoil(ent, out var coil))
            return false;

        if (FillAmount(coil, apc) <= 0f)
        {
            _ready.Tell(ent, coil.Comp.Charge >= coil.Comp.MaxCharge ? "wg-coil-full" : "wg-coil-apc-empty");
            return false;
        }

        return _doAfter.TryStartDoAfter(Touch(ent, apc, coil.Comp.PullTime, new WGCoilFillDoAfterEvent()));
    }

    private float FillAmount(Entity<WGEnergyCoilComponent> coil, EntityUid apc)
    {
        if (!TryComp(apc, out BatteryComponent? battery))
            return 0f;

        return MathF.Min(MathF.Min(coil.Comp.Pull, coil.Comp.MaxCharge - coil.Comp.Charge), battery.CurrentCharge);
    }

    private void OnFilled(Entity<WGCoilBodyComponent> ent, ref WGCoilFillDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } apc)
            return;

        args.Handled = true;
        if (_ready.Refuses(ent) || !IsSource(apc) || !TryGetCoil(ent, out var coil))
            return;

        var amount = FillAmount(coil, apc);
        if (amount <= 0f || !_battery.TryUseCharge(apc, amount))
            return;

        SetCharge(ent, coil, coil.Comp.Charge + amount);
        _audio.PlayPvs(coil.Comp.FillSound, apc);
        Report(ent, coil);
    }

    /// <summary>A job done with a hand on something, standing still.</summary>
    private DoAfterArgs Touch(EntityUid user, EntityUid target, TimeSpan time, DoAfterEvent ev) =>
        new(EntityManager, user, time, ev, user, target)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };

    /// <summary>Tells the Synth what the coil holds now.</summary>
    private void Report(EntityUid body, Entity<WGEnergyCoilComponent> coil)
    {
        _popup.PopupEntity(Loc.GetString("wg-coil-level",
            ("charge", (int) MathF.Round(coil.Comp.Charge)), ("max", (int) coil.Comp.MaxCharge)), body, body);
    }

    #endregion

    private void OnBuildPanel(Entity<WGCoilBodyComponent> ent, ref WGChassisPanelBuildEvent args)
    {
        if (!TryGetCoil(ent, out var coil))
            return;

        args.Synth.Coil = new WGCoilEntry
        {
            Charge = coil.Comp.Charge,
            MaxCharge = coil.Comp.MaxCharge,
            Hot = HasComp<WGCoilHotComponent>(ent),
            Feeding = TryComp(ent, out WGCoilFeedingComponent? feeding) && Exists(feeding.Machine) ? Name(feeding.Machine) : string.Empty,
            WeaponWait = MathF.Max(0f, (float) (ent.Comp.NextWeapon - _timing.CurTime).TotalSeconds),
        };
    }
}