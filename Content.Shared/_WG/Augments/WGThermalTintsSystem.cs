using Content.Shared._Starlight.Shadekin;
using Content.Shared._White.Overlays;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.NightVision;
using Content.Shared.Overlays;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._WG.Augments;

/// <summary>
/// Sets <see cref="WGThermalTintsComponent"/> eyes' night vision to the phosphor their owner picks, and mirrors the
/// thermal vision's pulse length and wash for the client.
/// </summary>
public sealed partial class WGThermalTintsSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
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
        SubscribeAllEvent<WGPhosphorPickEvent>(OnPick);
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

        // A body with night vision of its own keeps it when the eyes go: hand it back without their phosphor.
        if (_timing.ApplyingState
            || TerminatingOrDeleted(ent)
            || ent.Comp.BodyPhosphor is not { } own
            || !TryComp<NightVisionComponent>(ent, out var night))
            return;

        night.PhosphorColor = own;
        Dirty(ent, night);
        _nightVision.SetEnabled((ent, night), DarkShadekin(ent));
    }

    private void OnPick(WGPhosphorPickEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is { } user && TryGetEntity(msg.Action, out var action))
            Pick(user, action.Value, msg.Index);
    }

    /// <summary>
    /// Sets a body's night vision to a phosphor its eyes have, or off for -1, through the eyes' own action, which has to
    /// be usable.
    /// </summary>
    public bool Pick(EntityUid user, EntityUid action, int index)
    {
        if (!TryComp<WGThermalTintsComponent>(user, out var tints)
            || index < -1
            || index >= tints.Phosphors.Count
            || index == tints.Index
            || Prototype(action)?.ID != tints.Action.Id
            || !_actions.TryGetActionData(action, out var data, false)
            || data.AttachedEntity != user
            || !_actions.ValidAction(data)
            || data.CheckConsciousness && !_blocker.CanConsciouslyPerformAction(user))
            return false;

        Entity<WGThermalTintsComponent> ent = (user, tints);
        SetPhosphor(ent, index);
        _actions.StartUseDelay(action);

        if (!_timing.IsFirstTimePredicted)
            return true;

        if (index < 0)
        {
            _audio.PlayLocal(ent.Comp.OffSound, ent, ent);
        }
        else
        {
            _audio.PlayLocal(ent.Comp.SwapSound, ent, ent);
            _audio.PlayLocal(ent.Comp.ChirpSound, ent, ent);
        }

        var swapped = new WGThermalTintSwappedEvent(index < 0 ? OffColor : ent.Comp.Phosphors[index]);
        RaiseLocalEvent(ent, ref swapped);
        return true;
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
