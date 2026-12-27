using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.AiCoreCell;
using Content.Shared.Access.Systems;
using Content.Shared.Alert;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Emp;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Wires;
using Robust.Server.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.AiCoreCell;

/// <summary>
/// Runs AI cores from their grid, or from the cell in them while that gives nothing. Without either the AI sleeps
/// (.Sleep). It also warns of anyone who opens or unwrenches a core (.Moving), and lets the AI
/// hold on to the floor (.Bolts).
/// </summary>
public sealed partial class WGAiCoreCellSystem : EntitySystem
{
    /// <summary>Above any level that is warned of.</summary>
    public const int NotWarned = 101;

    /// <summary>Levels of charge the AI is warned at, in percent, the lowest first.</summary>
    private static readonly int[] WarnAt = { 5, 10, 25 };

    /// <summary>The level at which people beside the core hear it too.</summary>
    private const int BeepAt = 10;

    /// <summary>Looks on the cell before the AI is told, so a flicker of the grid says nothing.</summary>
    private const int LooksToTell = 3;

    private static readonly TimeSpan LookInterval = TimeSpan.FromSeconds(1);
    private static readonly ProtoId<AlertPrototype> CellAlert = "WGAiCoreCell";
    private static readonly ProtoId<AlertPrototype> NoCellAlert = "WGAiCoreCellNone";
    private static readonly ProtoId<AlertCategoryPrototype> AlertCategory = "Battery";

    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;

    private bool _needsPower;
    private float _drain;
    private TimeSpan _nextLook;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGAiCoreCellComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGAiCoreCellComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGAiCoreCellComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<WGAiCoreCellComponent, EmpPulseEvent>(OnEmpPulse);
        SubscribeLocalEvent<WGAiCoreCellComponent, EmpDisabledRemovedEvent>(OnEmpEnd);
        InitializeSleep();
        InitializeMoving();
        InitializeBolts();

        Subs.CVar(_cfg, AiCoreCellCVars.NeedsPower, on => _needsPower = on, true);
        Subs.CVar(_cfg, AiCoreCellCVars.Drain, drain => _drain = MathF.Max(drain, 0f), true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextLook)
            return;

        _nextLook = _timing.CurTime + LookInterval;
        var query = EntityQueryEnumerator<WGAiCoreCellComponent, ApcPowerReceiverComponent>();
        while (query.MoveNext(out var uid, out var comp, out var power))
            Look((uid, comp), power, (float) LookInterval.TotalSeconds);
    }

    /// <summary>The cell in a core and what is in it.</summary>
    public Entity<BatteryComponent>? CellOf(EntityUid core)
    {
        return _slots.GetItemOrNull(core, WGAiCoreCellComponent.Slot) is { } cell && !TerminatingOrDeleted(cell) && TryComp<BatteryComponent>(cell, out var battery)
            ? new Entity<BatteryComponent>(cell, battery)
            : null;
    }

    /// <summary>Whether a core's grid gives it all it asks for. One that isn't wrenched down is on no grid's cables.</summary>
    private static bool OnGrid(ApcPowerReceiverComponent power)
    {
        return power.Provider != null && MathHelper.CloseToPercent(power.PowerReceived, power.Load);
    }

    private void OnMapInit(Entity<WGAiCoreCellComponent> ent, ref MapInitEvent args)
    {
        if (TryComp<ApcPowerReceiverComponent>(ent, out var power))
            Look(ent, power, 0f);
    }

    private void OnInserted(Entity<WGAiCoreCellComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == StationAiCoreComponent.Container)
            OnAiIn(ent);
        else if (args.Container.ID == WGAiCoreCellComponent.Slot && ent.Comp.Started)
            OnCellSwapped(ent, true);
    }

    private void OnRemoved(Entity<WGAiCoreCellComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == StationAiCoreComponent.Container)
            OnAiOut(args.Entity);
        else if (args.Container.ID == WGAiCoreCellComponent.Slot && !TerminatingOrDeleted(ent))
            OnCellSwapped(ent, false);
    }

    private void OnCellSwapped(Entity<WGAiCoreCellComponent> ent, bool put)
    {
        if (TryComp<ApcPowerReceiverComponent>(ent, out var power))
            Look(ent, power, 0f);

        if (put)
            Tell(ent, Loc.GetString("wg-ai-core-cell-in", ("percent", Percent(CellOf(ent)))));
        else
            Tell(ent, Loc.GetString("wg-ai-core-cell-out"));
    }

    /// <summary>A pulse puts the AI to sleep while it lasts, cell or not. What it takes out of the cell is the cell's own affair.</summary>
    private void OnEmpPulse(Entity<WGAiCoreCellComponent> ent, ref EmpPulseEvent args)
    {
        if (!_needsPower)
            return;

        args.Affected = true;
        args.Disabled = true;
        _power.SetPowerDisabled(ent, true);
    }

    private void OnEmpEnd(Entity<WGAiCoreCellComponent> ent, ref EmpDisabledRemovedEvent args)
    {
        if (!TerminatingOrDeleted(ent))
            _power.SetPowerDisabled(ent, false);
    }

    /// <summary>What a core needs once, when it is made or loaded: its first cell and a slot shut like its panel.</summary>
    private void Start(Entity<WGAiCoreCellComponent> ent)
    {
        if (!ent.Comp.Filled)
        {
            ent.Comp.Filled = true;
            if (_slots.GetItemOrNull(ent, WGAiCoreCellComponent.Slot) == null)
                TrySpawnInContainer(ent.Comp.StartingCell, ent, WGAiCoreCellComponent.Slot, out _);
        }

        _slots.SetLock(ent, WGAiCoreCellComponent.Slot, CompOrNull<WiresPanelComponent>(ent)?.Open != true);

        // A ship saved in the middle of a pulse.
        if (!HasComp<EmpDisabledComponent>(ent))
            _power.SetPowerDisabled(ent, false);

        StartBolts(ent);
        ent.Comp.Started = true;
    }

    /// <summary>Decides what a core runs on, and drains or charges its cell for the time since the last look.</summary>
    private void Look(Entity<WGAiCoreCellComponent> ent, ApcPowerReceiverComponent power, float seconds)
    {
        if (!ent.Comp.Started)
            Start(ent);

        // Somebody became the AI while the core was being unwrenched.
        if (ent.Comp.Wrenches.Count > 0 && BoltsHold(ent))
            StopWrenches(ent);

        if (!_needsPower)
        {
            _power.SetNeedsPower(ent, false, power);
            ent.Comp.LooksOnCell = 0;
            ClearAlert(ent);
            return;
        }

        if (power.PowerDisabled)
            return;

        var cell = CellOf(ent);
        var grid = OnGrid(power);
        if (cell is { } battery && seconds > 0f)
        {
            if (!grid)
                _battery.UseCharge(battery, _drain * seconds, battery);
            else if (!_battery.IsFull(battery, battery))
                _battery.SetCharge(battery, battery.Comp.CurrentCharge + ent.Comp.ChargeRate * seconds, battery);
        }

        // A core that says it needs no power runs whatever its grid does, so it doesn't blink as it goes over to its cell.
        _power.SetNeedsPower(ent, !grid && !(cell?.Comp.CurrentCharge > 0f), power);
        ShowAlert(ent, cell);
        if (seconds > 0f)
            TellCharge(ent, cell, grid);
    }

    /// <summary>Tells the AI when its core goes over to its cell and back, and warns it as the cell runs down.</summary>
    private void TellCharge(Entity<WGAiCoreCellComponent> ent, Entity<BatteryComponent>? cell, bool grid)
    {
        if (grid)
        {
            if (ent.Comp.LooksOnCell >= LooksToTell)
                Tell(ent, Loc.GetString("wg-ai-core-on-grid"));

            ent.Comp.LooksOnCell = 0;
            ent.Comp.Warned = NotWarned;
            return;
        }

        var percent = Percent(cell);
        if (cell == null || percent <= 0)
            return;

        if (ent.Comp.LooksOnCell < LooksToTell && ++ent.Comp.LooksOnCell == LooksToTell)
            Tell(ent, Loc.GetString("wg-ai-core-on-cell", ("percent", percent), ("minutes", Minutes(cell))));

        var level = NotWarned;
        foreach (var at in WarnAt)
        {
            if (percent > at)
                continue;

            level = at;
            break;
        }

        var before = ent.Comp.Warned;
        ent.Comp.Warned = level;
        if (level >= before)
            return;

        Tell(ent, Loc.GetString("wg-ai-core-low", ("percent", percent), ("minutes", Minutes(cell))), true);
        if (level <= BeepAt)
            _audio.PlayPvs(ent.Comp.LowSound, ent);
    }

    private void ShowAlert(Entity<WGAiCoreCellComponent> ent, Entity<BatteryComponent>? cell)
    {
        if (AiOf(ent) is not { } ai)
            return;

        if (cell is { } battery)
            _alerts.ShowAlert(ai, CellAlert, (short) Math.Clamp(MathF.Round(Fraction(battery) * 10f), 0f, 10f));
        else
            _alerts.ShowAlert(ai, NoCellAlert);
    }

    private void ClearAlert(EntityUid core)
    {
        if (AiOf(core) is { } ai)
            _alerts.ClearAlertCategory(ai, AlertCategory);
    }

    private static float Fraction(Entity<BatteryComponent> cell)
    {
        return cell.Comp.MaxCharge > 0f ? cell.Comp.CurrentCharge / cell.Comp.MaxCharge : 0f;
    }

    /// <summary>Rounded up, so a cell that still runs its core is never at nothing.</summary>
    private static int Percent(Entity<BatteryComponent>? cell)
    {
        return cell is { } battery ? (int) MathF.Ceiling(Fraction(battery) * 100f) : 0;
    }

    private int Minutes(Entity<BatteryComponent>? cell)
    {
        return cell is { } battery && _drain > 0f ? (int) MathF.Ceiling(battery.Comp.CurrentCharge / _drain / 60f) : 0;
    }

    private EntityUid? AiOf(EntityUid core)
    {
        return _stationAi.TryGetHeld(new Entity<StationAiCoreComponent?>(core, null), out var ai) ? ai : null;
    }

    /// <summary>A chat line for the AI of a core, wherever it is, and a popup for what can't wait.</summary>
    private void Tell(EntityUid core, string text, bool urgent = false)
    {
        if (AiOf(core) is not { } ai)
            return;

        var body = _stationAi.WGBodyOf(ai);
        if (!TryComp<ActorComponent>(body, out var actor))
            return;

        _chat.DispatchServerMessage(actor.PlayerSession, text);
        if (urgent)
            _popup.PopupCursor(text, body, PopupType.LargeCaution);
    }
}
