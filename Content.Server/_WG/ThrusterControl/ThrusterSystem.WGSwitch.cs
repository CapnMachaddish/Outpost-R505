using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.ThrusterControl;
using Content.Shared.Popups;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ThrusterSystem
{
    /// <summary>The draw an engine is left with while switched off.</summary>
    private const float WgOffLoad = 1f;

    [Dependency] private IComponentFactory _wgFactory = default!;
    [Dependency] private SharedPopupSystem _wgPopup = default!;

    /// <summary>Switches an engine on or off. False when it already was.</summary>
    public bool WgSetThrusterEnabled(EntityUid uid, bool enabled, ThrusterComponent? thruster = null)
    {
        if (!Resolve(uid, ref thruster) || thruster.Enabled == enabled)
            return false;

        thruster.Enabled = enabled;

        // The load comes back even with no power, so the engine pays for itself once power returns.
        if (TryComp<ApcPowerReceiverComponent>(uid, out var receiver) && thruster.OriginalLoad != 0)
            receiver.Load = enabled ? thruster.OriginalLoad : WgOffLoad;

        if (!enabled)
            DisableThruster(uid, thruster);
        else if (CanEnable(uid, thruster))
            EnableThruster(uid, thruster);

        return true;
    }

    /// <summary>What an engine is doing, or the first thing that keeps it from running.</summary>
    public WGEngineState WgEngineState(EntityUid uid, ThrusterComponent thruster)
    {
        if (!thruster.Enabled)
            return WGEngineState.Off;
        if (thruster.IsOn)
            return WGEngineState.Running;
        if (WgCooling(uid))
            return WGEngineState.Overloaded;
        if (!this.IsPowered(uid, EntityManager))
            return WGEngineState.NoPower;
        if (thruster.RequireSpace && !NozzleExposed(Transform(uid)))
            return WGEngineState.Blocked;
        return WGEngineState.Stopped;
    }

    /// <summary>The draw to restore when an engine is switched on. A ship saved with it off holds only the idle draw.</summary>
    private float WgRatedLoad(EntityUid uid, ThrusterComponent thruster, ApcPowerReceiverComponent receiver)
    {
        if (thruster.Enabled || receiver.Load != WgOffLoad)
            return receiver.Load;

        return MetaData(uid).EntityPrototype is { } proto
               && proto.TryComp<ApcPowerReceiverComponent>(out var original, _wgFactory)
            ? original.Load
            : receiver.Load;
    }
}
