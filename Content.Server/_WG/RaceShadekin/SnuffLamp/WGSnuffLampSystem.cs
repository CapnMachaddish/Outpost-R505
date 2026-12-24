using Content.Server.Administration.Logs;
using Content.Server.Light.EntitySystems;
using Content.Shared._Starlight.Shadekin;
using Content.Shared._WG.RaceShadekin.SnuffLamp;
using Content.Shared._WG.Stealth;
using Content.Shared.Actions;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Light.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceShadekin.SnuffLamp;

/// <summary>
/// A Shadekin drinks the light of one wall lamp at a time. The lamp's own switch is never changed: it is only held dark
/// (<see cref="WGSnuffedLampComponent"/>), so taking that off always brings it back as it was.
/// </summary>
public sealed partial class WGSnuffLampSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PoweredLightSystem _lamps = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGCloakSystem _cloaks = default!;
    [Dependency] private WGShadekinShadeSystem _shade = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly List<EntityUid> _due = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSnuffLampComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGSnuffLampComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSnuffLampComponent, WGSnuffLampActionEvent>(OnAction);
        SubscribeLocalEvent<WGSnuffLampComponent, WGSnuffLampDoAfterEvent>(OnDrunk);
    }

    private void OnMapInit(Entity<WGSnuffLampComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
        DescribeAction(ent);
    }

    private void OnShutdown(Entity<WGSnuffLampComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        _due.Clear();
        var dark = EntityQueryEnumerator<WGSnuffedLampComponent>();
        while (dark.MoveNext(out var lamp, out var snuffed))
        {
            if (now >= snuffed.Until)
                _due.Add(lamp);
        }

        foreach (var lamp in _due)
        {
            RemComp<WGSnuffedLampComponent>(lamp);
            Refresh(lamp);
        }

        var query = EntityQueryEnumerator<WGSnuffLampComponent, ShadekinComponent>();
        while (query.MoveNext(out var uid, out var snuff, out var shadekin))
        {
            if (now < snuff.NextUpdate)
                continue;

            snuff.NextUpdate = now + Interval;
            if (_mobState.IsAlive(uid))
                Store((uid, snuff), shadekin.CurrentState);
        }
    }

    /// <summary>Has the lamp look again at whether it shines. Its switch stays as it is.</summary>
    private void Refresh(EntityUid lamp)
    {
        if (TryComp<PoweredLightComponent>(lamp, out var light))
            _lamps.SetState(lamp, light.On, light);
    }

    /// <summary>One second in this light: darkness fills the charges, but not in a closed container, and annoying light and up empties them.</summary>
    private void Store(Entity<WGSnuffLampComponent> ent, ShadekinState state)
    {
        var before = Charges(ent.Comp);
        if (state == ShadekinState.Dark && !_shade.ShutIn(ent))
            ent.Comp.Stored += Interval;
        else if (state >= ShadekinState.Annoying)
            ent.Comp.Stored -= Interval * (ent.Comp.ChargeTime / ent.Comp.DrainTime);
        else
            return;

        var full = ent.Comp.ChargeTime * ent.Comp.MaxCharges;
        if (ent.Comp.Stored > full)
            ent.Comp.Stored = full;
        else if (ent.Comp.Stored < TimeSpan.Zero)
            ent.Comp.Stored = TimeSpan.Zero;

        var charges = Charges(ent.Comp);
        if (charges == before)
            return;

        DescribeAction(ent);
        _popup.PopupEntity(Loc.GetString(charges > before ? "wg-snuff-lamp-charge-gained" : "wg-snuff-lamp-charge-lost",
            ("charges", charges), ("max", ent.Comp.MaxCharges)), ent, ent);
    }

    /// <summary>How many lamps the stored time is good for.</summary>
    public static int Charges(WGSnuffLampComponent snuff)
    {
        return (int) (snuff.Stored / snuff.ChargeTime);
    }

    private void DescribeAction(Entity<WGSnuffLampComponent> ent)
    {
        if (ent.Comp.ActionEntity is { } action)
        {
            _metaData.SetEntityDescription(action, Loc.GetString("wg-snuff-lamp-action-desc",
                ("charges", Charges(ent.Comp)), ("max", ent.Comp.MaxCharges)));
        }
    }

    private void OnAction(Entity<WGSnuffLampComponent> ent, ref WGSnuffLampActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TrySnuff(ent, args.Target);
    }

    /// <summary>Lays a hand on a lamp. It crackles and flickers for everyone near until it goes out.</summary>
    public bool TrySnuff(Entity<WGSnuffLampComponent> ent, EntityUid lamp)
    {
        if (Refusal(ent, lamp) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return false;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.TouchTime, new WGSnuffLampDoAfterEvent(), ent, lamp)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        if (!HasComp<BlinkingPoweredLightComponent>(lamp))
        {
            var blinking = EnsureComp<BlinkingPoweredLightComponent>(lamp);
            blinking.StopBlinkingTime = _timing.CurTime + ent.Comp.TouchTime;
            Dirty(lamp, blinking);
        }

        _audio.PlayPvs(ent.Comp.Crackle, lamp);
        _popup.PopupEntity(Loc.GetString("wg-snuff-lamp-start", ("user", Identity.Entity(ent, EntityManager))), lamp);
        return true;
    }

    private void OnDrunk(Entity<WGSnuffLampComponent> ent, ref WGSnuffLampDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } lamp)
            return;

        args.Handled = true;
        if (Refusal(ent, lamp) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason), ent, ent);
            return;
        }

        ent.Comp.Stored -= ent.Comp.ChargeTime;
        ent.Comp.Lamp = lamp;
        DescribeAction(ent);

        var snuffed = EnsureComp<WGSnuffedLampComponent>(lamp);
        snuffed.Until = _timing.CurTime + ent.Comp.OutTime;
        snuffed.By = ent;
        Refresh(lamp);
        _audio.PlayPvs(ent.Comp.Crackle, lamp);
        _popup.PopupEntity(Loc.GetString("wg-snuff-lamp-out"), lamp);
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(ent):user} put out {ToPrettyString(lamp):target} for {ent.Comp.OutTime.TotalSeconds} seconds at {Transform(lamp).Coordinates:coordinates}");
    }

    /// <summary>Why this lamp can't be put out now, as a text ID, or null if it can.</summary>
    private string? Refusal(Entity<WGSnuffLampComponent> ent, EntityUid lamp)
    {
        if (!TryComp<PoweredLightComponent>(lamp, out var light) || Prototype(lamp) is not { } prototype || !ent.Comp.Lamps.Contains(prototype.ID))
            return "wg-snuff-lamp-not-a-lamp";

        if (!light.CurrentLit)
            return "wg-snuff-lamp-not-lit";

        if (Charges(ent.Comp) < 1)
            return "wg-snuff-lamp-no-charge";

        if (TryComp<WGSnuffedLampComponent>(ent.Comp.Lamp, out var snuffed) && snuffed.By == ent.Owner)
            return "wg-snuff-lamp-one-at-a-time";

        if (_cloaks.IsCloaked(ent))
            return "wg-snuff-lamp-cloaked";

        return _hands.TryGetEmptyHand(ent, out _) ? null : "wg-snuff-lamp-no-hand";
    }
}
