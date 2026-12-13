using Content.Shared._Starlight.Shadekin;
using Content.Shared._White.Overlays;
using Content.Shared.Actions;
using Content.Shared.NightVision;
using Content.Shared.Overlays;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Augments;

/// <summary>
/// Cycles <see cref="WGThermalTintsComponent"/> eyes' night vision through its phosphors, and mirrors the thermal
/// vision's pulse length and wash for the client.
/// </summary>
public sealed partial class WGThermalTintsSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedNightVisionSystem _nightVision = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>The colour of the swap glitch when the night vision switches off.</summary>
    private static readonly Color OffColor = Color.FromHex("#9aa3a8");

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGThermalTintsComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGThermalTintsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGThermalTintsComponent, WGCycleThermalTintEvent>(OnCycle);
    }

    private void OnMapInit(Entity<WGThermalTintsComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);

        // The organ adds the thermal vision ahead of this.
        if (!TryComp<ThermalVisionComponent>(ent, out var thermal))
            return;

        ent.Comp.ThermalPulseTime = thermal.PulseTime;
        ent.Comp.ThermalTint = thermal.Tint;
        Dirty(ent);
    }

    private void OnShutdown(Entity<WGThermalTintsComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    private void OnCycle(Entity<WGThermalTintsComponent> ent, ref WGCycleThermalTintEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        var next = ent.Comp.Index + 1 < ent.Comp.Phosphors.Count ? ent.Comp.Index + 1 : -1;
        SetPhosphor(ent, next);

        if (!_timing.IsFirstTimePredicted)
            return;

        if (next < 0)
        {
            _audio.PlayLocal(ent.Comp.OffSound, ent, ent);
        }
        else
        {
            _audio.PlayLocal(ent.Comp.SwapSound, ent, ent);
            _audio.PlayLocal(ent.Comp.ChirpSound, ent, ent);
        }

        var swapped = new WGThermalTintSwappedEvent(next < 0 ? OffColor : ent.Comp.Phosphors[next]);
        RaiseLocalEvent(ent, ref swapped);
    }

    /// <summary>
    /// Sets the night vision to a phosphor, or off for -1. Off hands the night vision back as the body had it: its own
    /// phosphor, and on for a Shadekin in the dark.
    /// </summary>
    public void SetPhosphor(Entity<WGThermalTintsComponent> ent, int index)
    {
        ent.Comp.Index = index;
        Dirty(ent);

        if (!TryComp<NightVisionComponent>(ent, out var night))
            return;

        var on = index >= 0 && index < ent.Comp.Phosphors.Count;
        var phosphor = on ? ent.Comp.Phosphors[index] : ent.Comp.BodyPhosphor;
        if (on)
            ent.Comp.BodyPhosphor ??= night.PhosphorColor;
        else
            ent.Comp.BodyPhosphor = null;

        if (phosphor is { } color && night.PhosphorColor != color)
        {
            night.PhosphorColor = color;
            Dirty(ent, night);
        }

        _nightVision.SetEnabled((ent, night), on || DarkShadekin(ent));
    }

    /// <summary>Whether the body's eyes are on a night-vision phosphor, which holds the night vision on in any light.</summary>
    public bool InNightVision(EntityUid body)
    {
        return TryComp<WGThermalTintsComponent>(body, out var tints)
               && tints.Index >= 0
               && tints.Index < tints.Phosphors.Count;
    }

    private bool DarkShadekin(EntityUid body)
    {
        return TryComp<ShadekinComponent>(body, out var shadekin) && shadekin.CurrentState == ShadekinState.Dark;
    }
}
