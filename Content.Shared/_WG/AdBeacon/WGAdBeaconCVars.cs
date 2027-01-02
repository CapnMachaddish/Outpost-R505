using Robust.Shared.Configuration;

namespace Content.Shared._WG.AdBeacon;

/// <summary>Tuning for ad beacons, replicated so the client shows the price the server charges.</summary>
[CVarDefs]
public sealed class WGAdBeaconCVars
{
    /// <summary>Thalers for each ship that gets an advert.</summary>
    public static readonly CVarDef<int> Price =
        CVarDef.Create("wg.ad_beacon.price", 500, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Most thalers a beacon holds.</summary>
    public static readonly CVarDef<int> MaxCash =
        CVarDef.Create("wg.ad_beacon.max_cash", 50000, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Longest advert text, in characters.</summary>
    public static readonly CVarDef<int> MaxTextLength =
        CVarDef.Create("wg.ad_beacon.max_text_length", 150, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Least range an advert can be set to, in metres. New beacons start with it.</summary>
    public static readonly CVarDef<float> ShipRange =
        CVarDef.Create("wg.ad_beacon.ship_range", 500f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Farthest an advert can reach ships, in metres.</summary>
    public static readonly CVarDef<float> ShipRangeMax =
        CVarDef.Create("wg.ad_beacon.ship_range_max", 3000f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Seconds before an advertiser can reach the same ship again.</summary>
    public static readonly CVarDef<float> Cooldown =
        CVarDef.Create("wg.ad_beacon.cooldown", 900f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Seconds a ship gets between adverts from all beacons together.</summary>
    public static readonly CVarDef<float> RecipientGap =
        CVarDef.Create("wg.ad_beacon.recipient_gap", 60f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>How far out a ship has to go to count as having left, as a multiple of the range.</summary>
    public static readonly CVarDef<float> LeaveMultiplier =
        CVarDef.Create("wg.ad_beacon.leave_multiplier", 1.25f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>How long Block Ads stays on.</summary>
    public static readonly TimeSpan BlockAdsDuration = TimeSpan.FromHours(2);
}
