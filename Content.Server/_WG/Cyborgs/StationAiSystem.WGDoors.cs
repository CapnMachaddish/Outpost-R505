using Content.Server._WG.Cyborgs;
using Content.Server.Administration.Logs;
using Content.Shared._Rat.Overwatch;
using Content.Shared.Database;
using Content.Shared.Silicons.StationAi;

namespace Content.Server.Silicons.StationAi;

public sealed partial class StationAiSystem
{
    [Dependency] private IAdminLogManager _wgAdminLog = default!;
    [Dependency] private WGAiDoorSystem _wgDoors = default!;
    [Dependency] private WGAiShockSystem _wgShock = default!;

    protected override bool WGMayWatch(RatOverwatchWatchingComponent watching, EntityUid person) => _wgDoors.MayWatch(watching, person);

    protected override bool WGDoorActionNow(EntityUid ai, EntityUid door, BaseStationAiAction action)
    {
        if (base.WGDoorActionNow(ai, door, action))
            return true;

        if (action is StationAiEmergencyAccessEvent { EmergencyAccess: true })
            _wgDoors.TryStart(ai, door);

        return false;
    }

    protected override void WGStartShock(EntityUid ai, EntityUid door) => _wgShock.Start(ai, door);

    protected override void WGStopShock(EntityUid door) => _wgShock.Stop(door);

    protected override void WGLogDoorChange(EntityUid ai, EntityUid door, WGDoorState before, WGDoorState after)
    {
        _wgAdminLog.Add(LogType.WGShipAi, LogImpact.Low,
            $"{ToPrettyString(ai):player} changed {ToPrettyString(door):door} as its AI: bolts {before.Bolted} to {after.Bolted}, emergency access {before.Emergency} to {after.Emergency}, shock {before.Electrified} to {after.Electrified}");
    }
}
