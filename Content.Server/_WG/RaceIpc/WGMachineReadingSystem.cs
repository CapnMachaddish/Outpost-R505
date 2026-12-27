using System.Linq;
using Content.Server._WG.Synthetics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Server.Radiation.Components;
using Content.Shared._WG.RaceIpc;
using Content.Shared._WG.Wolfmed.Hud;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.DoAfter;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceIpc;

/// <summary>
/// Reads one gauge out loud: the air or the radiation where the machine stands, its charge or its worst fault. The
/// numbers are taken when the reading is given, and nobody can change them. It is only ever spoken, so there is no
/// paper to alter, copy or stamp.
/// </summary>
public sealed partial class WGMachineReadingSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private WGChassisPanelSystem _panel = default!;
    [Dependency] private WGIpcReadySystem _ready = default!;
    [Dependency] private WGServiceRecordSystem _service = default!;

    /// <summary>What each number is rounded to: coarser than the tool made for the job.</summary>
    private const float PressureStep = 5f;

    private const float TemperatureStep = 5f;
    private const float RadiationStep = 0.5f;
    private const float ChargeStep = 5f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMachineReadingComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGMachineReadingComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGMachineReadingComponent, WGMachineReadingDoAfterEvent>(OnTaken);
        SubscribeNetworkEvent<WGPickGaugeMessage>(OnPick);
    }

    private void OnMapInit(Entity<WGMachineReadingComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGMachineReadingComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnPick(WGPickGaugeMessage msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } uid && TryComp<WGMachineReadingComponent>(uid, out var reading))
            TryStart((uid, reading), msg.Gauge);
    }

    /// <summary>Starts a reading, or says why not. One that is broken off costs no wait.</summary>
    public bool TryStart(Entity<WGMachineReadingComponent> ent, WGReadingGauge gauge)
    {
        if (!Enum.IsDefined(gauge) || !HasGauge(ent, gauge) || Refuses(ent))
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, ent, ent.Comp.Delay, new WGMachineReadingDoAfterEvent(gauge), ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            RequireCanInteract = false,
            MultiplyDelay = false,
        });
    }

    /// <summary>Whether the body has this gauge. Without a chassis there is no charge and no fault to read.</summary>
    public bool HasGauge(EntityUid uid, WGReadingGauge gauge)
    {
        return gauge is WGReadingGauge.Air or WGReadingGauge.Radiation || _panel.IsSynthetic(uid);
    }

    private bool Refuses(Entity<WGMachineReadingComponent> ent)
    {
        if (_ready.Refuses(ent))
            return true;

        if (!_blocker.CanSpeak(ent))
        {
            _ready.Tell(ent, "wg-ipc-refuse-mute");
            return true;
        }

        if (_timing.CurTime >= ent.Comp.NextReading)
            return false;

        _ready.Tell(ent, "wg-ipc-reading-soon");
        return true;
    }

    private void OnTaken(Entity<WGMachineReadingComponent> ent, ref WGMachineReadingDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (!HasGauge(ent, args.Gauge) || Refuses(ent))
            return;

        ent.Comp.NextReading = _timing.CurTime + ent.Comp.Cooldown * _service.ReadingWait(ent);
        _audio.PlayPvs(ent.Comp.Sound, ent);
        _chat.WgSayReading(ent, Read(ent, args.Gauge));
    }

    /// <summary>What the gauge says now, in words.</summary>
    public string Read(EntityUid uid, WGReadingGauge gauge)
    {
        return gauge switch
        {
            WGReadingGauge.Air => ReadAir(uid),
            WGReadingGauge.Radiation => ReadRadiation(uid),
            WGReadingGauge.Charge => ReadCharge(uid),
            _ => ReadFault(uid),
        };
    }

    private string ReadAir(EntityUid uid)
    {
        if (_atmosphere.GetTileMixture(uid) is not { } air || air.Pressure < 1f)
            return Loc.GetString("wg-ipc-reading-no-air");

        return Loc.GetString("wg-ipc-reading-air",
            ("pressure", RoundTo(air.Pressure, PressureStep)),
            ("temperature", RoundTo(air.Temperature - Atmospherics.T0C, TemperatureStep)));
    }

    /// <summary>What is on the tile and not what gets through the machine's clothes.</summary>
    private string ReadRadiation(EntityUid uid)
    {
        var rads = RoundTo(CompOrNull<RadiationReceiverComponent>(uid)?.CurrentRadiation ?? 0f, RadiationStep);
        return rads <= 0f
            ? Loc.GetString("wg-ipc-reading-no-radiation")
            : Loc.GetString("wg-ipc-reading-radiation", ("rads", rads));
    }

    private string ReadCharge(EntityUid uid)
    {
        if (!_panel.TryGetCell(uid, out var cell) || cell.Value.Comp.MaxCharge <= 0f)
            return Loc.GetString("wg-ipc-reading-no-cell");

        var percent = cell.Value.Comp.CurrentCharge / cell.Value.Comp.MaxCharge * 100f;
        return Loc.GetString("wg-ipc-reading-charge", ("percent", RoundTo(percent, ChargeStep)));
    }

    private string ReadFault(EntityUid uid)
    {
        var faults = CompOrNull<WolfmedSyntheticHudComponent>(uid)?.Faults;
        if (faults == null || faults.Count == 0)
            return Loc.GetString("wg-ipc-reading-no-fault");

        // The newest of the most serious ones.
        var worst = faults.MaxBy(fault => fault.Severity);
        var part = worst.Name.Length > 0 ? worst.Name : Loc.GetString(WolfmedSyntheticHudLineSystem.PartKey(worst.Part));
        return Loc.GetString("wg-ipc-reading-fault", ("part", part), ("fault", Loc.GetString(worst.Line)));
    }

    private static float RoundTo(float value, float step)
    {
        return MathF.Round(value / step) * step;
    }
}
