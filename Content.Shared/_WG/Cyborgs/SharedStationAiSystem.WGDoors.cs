using Content.Shared._Rat.Overwatch;
using Content.Shared.Doors.Components;
using Content.Shared.Electrocution;
using Content.Shared.Station.Components;

namespace Content.Shared.Silicons.StationAi;

public abstract partial class SharedStationAiSystem
{
    /// <summary>How near the crewmate an AI watches by body camera another ship's door has to be, in tiles.</summary>
    public const float WGDoorWatchRange = 3f;

    /// <summary>What an AI can change about a door, to tell afterwards whether it did.</summary>
    protected readonly record struct WGDoorState(bool? Bolted, bool? Emergency, bool? Electrified);

    /// <summary>
    /// Whether something is on an AI's own ship or station: on the grid of its core, or on another grid of the same
    /// station. A docked ship is a station of its own, so it isn't.
    /// </summary>
    public bool WGIsOwn(EntityUid ai, EntityUid target)
    {
        if (Transform(ai).GridUid is not { } home || Transform(target).GridUid is not { } grid)
            return false;

        return home == grid
            || TryComp<StationMemberComponent>(home, out var ours)
            && TryComp<StationMemberComponent>(grid, out var theirs)
            && ours.WGStation != null
            && ours.WGStation == theirs.WGStation;
    }

    /// <summary>Whether an AI may open a door's menu: one of its own, or one beside the crewmate it is watching.</summary>
    public bool WGDoorInReach(EntityUid ai, EntityUid door)
    {
        return WGIsOwn(ai, door) || WGNearWatched(ai, door, out _);
    }

    /// <summary>Whether something is within <see cref="WGDoorWatchRange"/> of the crewmate an AI is watching by body camera.</summary>
    public bool WGNearWatched(EntityUid ai, EntityUid target, out EntityUid watched)
    {
        watched = default;
        if (!TryComp<RatOverwatchWatchingComponent>(ai, out var watching)
            || watching.Watching is not { } person
            || TerminatingOrDeleted(person)
            || !WGMayWatch(watching, person))
            return false;

        watched = person;
        var at = _xforms.GetMapCoordinates(person);
        var to = _xforms.GetMapCoordinates(target);
        return at.MapId == to.MapId && (at.Position - to.Position).LengthSquared() <= WGDoorWatchRange * WGDoorWatchRange;
    }

    /// <summary>Whether an AI has a working core to act from.</summary>
    public bool WGCanAct(EntityUid ai) => ValidateAi((ai, null));

    /// <summary>
    /// Whether a watched crewmate still counts: alive, wearing a camera that is on, and one the console offers. Only the
    /// server knows.
    /// </summary>
    protected virtual bool WGMayWatch(RatOverwatchWatchingComponent watching, EntityUid person) => true;

    /// <summary>
    /// Whether what an AI picked in a door's menu happens now. On another ship nothing does: the server starts the slow
    /// override instead, and only for emergency access.
    /// </summary>
    protected virtual bool WGDoorActionNow(EntityUid ai, EntityUid door, BaseStationAiAction action) => WGIsOwn(ai, door);

    /// <summary>Starts the warning before an AI's door is shocked. Server only.</summary>
    protected virtual void WGStartShock(EntityUid ai, EntityUid door)
    {
    }

    /// <summary>Ends the warning on a door before its shock comes. Server only.</summary>
    protected virtual void WGStopShock(EntityUid door)
    {
    }

    /// <summary>Writes a door change an AI made to the admin log. Server only.</summary>
    protected virtual void WGLogDoorChange(EntityUid ai, EntityUid door, WGDoorState before, WGDoorState after)
    {
    }

    /// <summary>A door's bolts, emergency access and shock, each null when it has none.</summary>
    protected WGDoorState WGReadDoor(EntityUid door)
    {
        return new WGDoorState(
            CompOrNull<DoorBoltComponent>(door)?.BoltsDown,
            CompOrNull<AirlockComponent>(door)?.EmergencyAccess,
            CompOrNull<ElectrifiedComponent>(door)?.Enabled);
    }
}
