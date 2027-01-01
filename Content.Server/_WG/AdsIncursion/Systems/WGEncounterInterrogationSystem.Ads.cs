using Content.Server._WG.AdsIncursion.Systems;
using Content.Server._WG.Encounters.Components;

namespace Content.Server._WG.Encounters.Systems;

public sealed partial class WGEncounterInterrogationSystem
{
    private const string AdsSide = "ads";

    [Dependency] private WGAdsThreatScanSystem _adsThreatScan = default!;

    private bool OnAdsAnswered(Call call, EntityUid console)
    {
        if (call.Ship.Side != AdsSide)
            return false;

        var now = _timing.CurTime;
        call.ScanResultAt = now + WGAdsThreatScanSystem.DefaultScanDuration;
        if (_adsThreatScan.IsKnownHostile(call.Target))
        {
            call.ScanRule = "PriorAttack";
            call.ScanResultLine = "wg-ads-zone-hail-attacker";
            call.ThreatGrace = TimeSpan.Zero;
            Log.Info($"ADS ship {ToPrettyString(call.Ship.Grid)} recognized {ToPrettyString(call.Target)} as a known attacker.");
        }
        else if (_adsThreatScan.Scan(call.Target) is { } rule)
        {
            call.ScanRule = rule.Id;
            call.ScanResultLine = rule.ResultLine;
            call.ScanResultAt = now + rule.ScanDuration;
            call.ThreatGrace = rule.ThreatGrace;
        }

        _hailing.Say(console, call.Operator, Loc.GetString("wg-ads-zone-hail-scanning"));
        Log.Info($"ADS ship {ToPrettyString(call.Ship.Grid)} began scan '{call.ScanRule ?? "Clear"}' of {ToPrettyString(call.Target)}.");
        return true;
    }

}
