using Content.Shared.Database;
using Content.Shared.Silicons.StationAi;

namespace Content.Server.Atmos.Monitor.Systems;

public sealed partial class AirAlarmSystem
{
    /// <summary>The log group of a change to an air alarm: an AI's own for an AI, the usual one for anybody else.</summary>
    private LogType WgLogType(EntityUid actor)
    {
        return HasComp<StationAiHeldComponent>(actor) ? LogType.WGShipAi : LogType.AtmosDeviceSetting;
    }
}
