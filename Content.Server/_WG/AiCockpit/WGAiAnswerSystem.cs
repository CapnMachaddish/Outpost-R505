using Content.Server._WG.AiSight;
using Content.Server.Power.EntitySystems;
using Content.Shared._WG.AiCockpit;
using Content.Shared._WG.AiCoreCell;
using Content.Shared.Doors.Components;
using Content.Shared.Holopad;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Content.Shared.Power.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Player;

namespace Content.Server._WG.AiCockpit;

/// <summary>Works out why an AI's click does nothing, and tells its player.</summary>
public sealed partial class WGAiAnswerSystem : SharedWGAiAnswerSystem
{
    /// <summary>How far from its pad an AI's hologram covers what is behind it, in tiles. The figure stands half a tile up.</summary>
    private const float FigureReach = 1.1f;

    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGAiSightSystem _sight = default!;

    protected override bool Answer(EntityUid ai, EntityUid target)
    {
        if (!TryComp<ActorComponent>(ai, out var actor) || WhyNot(ai, target) is not { } reason)
            return false;

        RaiseNetworkEvent(new WGAiRefusalEvent(GetNetEntity(target), reason), actor.PlayerSession);
        return true;
    }

    /// <summary>
    /// Why a click of an AI on something does nothing, or null if it does something, if the AI sleeps or clicked itself, or if it
    /// isn't to know that the thing is there.
    /// </summary>
    public WGAiRefusal? WhyNot(EntityUid ai, EntityUid target)
    {
        if (TerminatingOrDeleted(target) || HasComp<WGAiAsleepComponent>(ai) || IsItself(ai, target) || _sight.IsKeptFrom(ai, target))
            return null;

        // An AI that looks out of its core works nothing, whatever it clicks.
        if (StationAi.WGTryGetCore(ai, out var core) && StationAi.WGLooksFromCore(ai))
            return StationAi.WGIsLoose(core.Owner) ? WGAiRefusal.CoreLoose : WGAiRefusal.NoPower;

        // Another side's station has a line of its own (AiStations), and no camera or grid is the reason.
        if (StationAi.WGStationRefuses(ai, target))
            return null;

        // A door beside a watched crewmate opens its menu on another ship too. An answer mustn't tell of what no camera shows.
        if (!StationAi.WGDoorInReach(ai, target))
            return _sight.ShowsPlace(ai, target) ? WGAiRefusal.OtherShip : null;

        if (!TryComp<StationAiWhitelistComponent>(target, out var machine))
            return IsBehindFigure(ai, target) ? null : WGAiRefusal.NeedsHands;

        if (!machine.Enabled)
            return WGAiRefusal.WireCut;

        if (!StationAi.WGCanAct(ai))
            return WGAiRefusal.CoreLoose;

        var powered = _power.IsPowered(target);
        if (!_interaction.InRangeAndAccessible(ai, target))
            return powered || machine.WGNeedsCamera ? WGAiRefusal.NoCamera : WGAiRefusal.NoPower;

        if (!powered && (HasComp<ActivatableUIRequiresPowerComponent>(target) || HasComp<AirlockComponent>(target)))
            return WGAiRefusal.NoPower;

        // The helm has a line of its own.
        return HasComp<ActivatableUIRequiresLockComponent>(target) && TryComp<LockComponent>(target, out var bolt) && bolt.Locked
            ? WGAiRefusal.Locked
            : null;
    }

    /// <summary>Whether an AI clicked itself: its core, its eye, or its hologram.</summary>
    private bool IsItself(EntityUid ai, EntityUid target)
    {
        if (TryComp<HolopadHologramComponent>(target, out var hologram) && hologram.LinkedEntity == ai)
            return true;

        return StationAi.WGTryGetCore(ai, out var core) && (target == core.Owner || target == core.Comp?.RemoteEntity);
    }

    /// <summary>
    /// Whether something stands where an AI's hologram does. A hologram takes no clicks, so one on the figure lands on what is
    /// behind it. A machine there still works, and still says why if it doesn't.
    /// </summary>
    private bool IsBehindFigure(EntityUid ai, EntityUid target)
    {
        return StationAi.WGTryGetCore(ai, out var core)
            && core.Comp is { Remote: false, RemoteEntity: { } figure }
            && !TerminatingOrDeleted(figure)
            && _transform.InRange(figure, target, FigureReach);
    }
}
