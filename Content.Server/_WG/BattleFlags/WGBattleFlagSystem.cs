using Content.Shared._Mono.Company;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.BattleFlags;
using Content.Shared._WG.WolfWeather;
using Content.Shared.Alert;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.BattleFlags;

/// <summary>
/// Raises and plants battle flags, steadies each flag's side while it stands near one, and tells that side when its
/// colours go up or come down.
/// </summary>
public sealed partial class WGBattleFlagSystem : EntitySystem
{
    /// <summary>The key the flag's pain suppression is held under.</summary>
    private const string PainKey = "WGBattleFlag";

    private static readonly ProtoId<AlertPrototype> UnderColoursAlert = "WGUnderColours";

    /// <summary>How long a body stays steadied after the last sweep that found it under a flag.</summary>
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(1);

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private PainSystem _pain = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<CompanyComponent>> _inRange = new();
    private TimeSpan _nextSweep;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGBattleFlagComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGBattleFlagComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<WGBattleFlagComponent, WGBattleFlagPlantDoAfterEvent>(OnPlantDoAfter);
        SubscribeLocalEvent<WGBattleFlagComponent, GotEquippedHandEvent>(OnPickedUp);
        SubscribeLocalEvent<WGBattleFlagComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGBattleFlagComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGBattleFlagComponent, PullStartedMessage>(OnPulled);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextSweep)
            return;

        _nextSweep = now + SweepInterval;
        Sweep(now);
    }

    /// <summary>Steadies everyone under a raised flag of their side, and drops those who have left one.</summary>
    public void Sweep(TimeSpan now)
    {
        var flags = EntityQueryEnumerator<WGBattleFlagComponent, TransformComponent>();
        while (flags.MoveNext(out var uid, out var flag, out var xform))
        {
            // A flag with no reach steadies nobody, and a lookup can't be asked for none.
            if (flag.Range <= 0f)
                continue;

            var raised = IsRaised((uid, flag, xform));
            if (!raised && !flag.WasRaised)
                continue;

            _inRange.Clear();
            _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(uid, xform), flag.Range, _inRange);

            // A flag set down to be planted has not fallen; one dropped, or whose bearer went down, has.
            if (raised != flag.WasRaised && !(flag.Planted && !raised))
                Announce(flag, raised ? "wg-battle-flag-raised" : "wg-battle-flag-fallen",
                    raised ? PopupType.Medium : PopupType.LargeCaution);

            flag.WasRaised = raised;
            if (!raised)
                continue;

            foreach (var (target, company) in _inRange)
            {
                if (flag.Companies.Contains(company.CompanyName))
                    Steady(target, flag, now);
            }
        }

        var steadied = EntityQueryEnumerator<WGUnderColoursComponent>();
        while (steadied.MoveNext(out var uid, out var under))
        {
            if (now < under.Until)
                continue;

            _alerts.ClearAlert(uid, UnderColoursAlert);
            _popup.PopupEntity(Loc.GetString("wg-battle-flag-lost"), uid, uid);
            RemCompDeferred<WGUnderColoursComponent>(uid);
        }
    }

    /// <summary>
    /// Whether the flag is up: planted and past its cooldown, or carried in the hands of a conscious member of its
    /// own side.
    /// </summary>
    public bool IsRaised(Entity<WGBattleFlagComponent?, TransformComponent?> flag)
    {
        if (!Resolve(flag, ref flag.Comp1, ref flag.Comp2, false))
            return false;

        // Planted, it stands on the ground itself: not shut in a crate, nor carried in anything.
        if (flag.Comp1.Planted)
        {
            return _timing.CurTime >= flag.Comp1.ActiveAt
                   && (flag.Comp2.ParentUid == flag.Comp2.GridUid || flag.Comp2.ParentUid == flag.Comp2.MapUid);
        }

        var bearer = flag.Comp2.ParentUid;
        return TryComp<HandsComponent>(bearer, out var hands)
               && _hands.IsHolding((bearer, hands), flag.Owner)
               && !_mobState.IsIncapacitated(bearer)
               && TryComp<CompanyComponent>(bearer, out var company)
               && flag.Comp1.Companies.Contains(company.CompanyName);
    }

    /// <summary>
    /// Stands the flag in the ground where it lies, or takes it back up. One set down from the hands takes its
    /// cooldown to take hold; <paramref name="atOnce"/> skips that, for a flag that starts out planted.
    /// </summary>
    public void SetPlanted(Entity<WGBattleFlagComponent> flag, bool planted, bool atOnce = true)
    {
        flag.Comp.Planted = planted;
        flag.Comp.ActiveAt = planted && !atOnce
            ? _timing.CurTime + TimeSpan.FromSeconds(flag.Comp.PlantCooldown)
            : TimeSpan.Zero;
        Dirty(flag);
        _appearance.SetData(flag, WGBattleFlagVisuals.Planted, planted);

        // A planted staff holds against the wind that would roll a dropped one away.
        if (TryComp<WindPushableComponent>(flag, out var pushable))
            pushable.Enabled = !planted;
    }

    private void Steady(EntityUid target, WGBattleFlagComponent flag, TimeSpan now)
    {
        if (_mobState.IsIncapacitated(target))
            return;

        var gained = !HasComp<WGUnderColoursComponent>(target);
        var under = EnsureComp<WGUnderColoursComponent>(target);
        var changed = gained
                      || MathF.Abs(under.SpeedModifier - flag.SpeedModifier) > 0.001f
                      || MathF.Abs(under.DoAfterMultiplier - flag.DoAfterMultiplier) > 0.001f;
        under.Until = now + Linger;
        under.StaminaCoefficient = flag.StaminaCoefficient;
        under.SpeedModifier = flag.SpeedModifier;
        under.DoAfterMultiplier = flag.DoAfterMultiplier;
        Dirty(target, under);

        if (changed)
            _movementSpeed.RefreshMovementSpeedModifiers(target);

        if (flag.PainSuppression > 0f && TryComp<PainComponent>(target, out var pain))
            _pain.SuppressPain((target, pain), PainKey, flag.PainSuppression, Linger);

        if (!gained)
            return;

        _alerts.ShowAlert(target, UnderColoursAlert);
        _popup.PopupEntity(Loc.GetString("wg-battle-flag-gained"), target, target);
    }

    /// <summary>Tells the flag's side in range (already gathered) what has become of it.</summary>
    private void Announce(WGBattleFlagComponent flag, string message, PopupType type)
    {
        foreach (var (target, company) in _inRange)
        {
            if (flag.Companies.Contains(company.CompanyName) && !_mobState.IsIncapacitated(target))
                _popup.PopupEntity(Loc.GetString(message), target, target, type);
        }
    }

    private void OnMapInit(Entity<WGBattleFlagComponent> ent, ref MapInitEvent args)
    {
        SetPlanted(ent, ent.Comp.Planted);
    }

    private void OnUseInHand(EntityUid uid, WGBattleFlagComponent flag, UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (Transform(args.User).GridUid == null)
        {
            _popup.PopupEntity(Loc.GetString("wg-battle-flag-no-ground"), args.User, args.User);
            return;
        }

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, flag.PlantDelay,
            new WGBattleFlagPlantDoAfterEvent(), uid, used: uid)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnPlantDoAfter(EntityUid uid, WGBattleFlagComponent flag, WGBattleFlagPlantDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (!_hands.TryDrop(args.User, uid))
            return;

        SetPlanted((uid, flag), true, atOnce: false);
        _popup.PopupEntity(Loc.GetString("wg-battle-flag-planted",
                ("user", Identity.Entity(args.User, EntityManager)),
                ("seconds", MathF.Round(flag.PlantCooldown))),
            uid, PopupType.Medium);
    }

    private void OnPickedUp(EntityUid uid, WGBattleFlagComponent flag, GotEquippedHandEvent args)
    {
        if (flag.Planted)
            SetPlanted((uid, flag), false);
    }

    /// <summary>A planted flag shut into anything is no longer planted.</summary>
    private void OnInserted(EntityUid uid, WGBattleFlagComponent flag, EntGotInsertedIntoContainerMessage args)
    {
        if (flag.Planted)
            SetPlanted((uid, flag), false);
    }

    /// <summary>Nor is one that is dragged out of the ground.</summary>
    private void OnPulled(EntityUid uid, WGBattleFlagComponent flag, PullStartedMessage args)
    {
        if (flag.Planted && args.PulledUid == uid)
            SetPlanted((uid, flag), false);
    }

    private void OnExamined(EntityUid uid, WGBattleFlagComponent flag, ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-battle-flag-examine", ("range", MathF.Round(flag.Range))));
        if (!flag.Planted)
            return;

        var left = flag.ActiveAt - _timing.CurTime;
        args.PushMarkup(left > TimeSpan.Zero
            ? Loc.GetString("wg-battle-flag-examine-settling", ("seconds", MathF.Ceiling((float) left.TotalSeconds)))
            : Loc.GetString("wg-battle-flag-examine-planted"));
    }
}
