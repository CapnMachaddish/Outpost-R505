using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.LogInvestigator;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Shared._WG.LogInvestigator;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;

namespace Content.Server._WG.PlayerPanel.Sections;

/// <summary>What the player did and what was done to them this round: the timeline and their latest log entries.</summary>
public sealed partial class WGRoundSection : WGPlayerPanelSection
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private WGPlayerPanelHistorySystem _history = default!;
    [Dependency] private WGPlayerPanelSystem _panels = default!;

    public const string LoadLogs = "LoadLogs";
    public const string OpenLogs = "OpenLogs";

    private const int MaxLogs = 50;

    public override string Id => WGPlayerPanelIds.Round;
    public override LocId Name => "wg-player-panel-section-round";
    public override string Icon => "clock-rotate-left";
    public override AdminFlags Flags => AdminFlags.Admin;
    public override int Order => 150;
    public override WGPlayerPanelWorks Works => WGPlayerPanelWorks.Account;

    public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
    {
        new(LoadLogs, "wg-player-panel-load-logs", AdminFlags.Logs) { Quiet = true },
        new(OpenLogs, "wg-player-panel-open-logs", AdminFlags.Logs) { Quiet = true },
    };

    public override WGPlayerPanelData GetData(WGPlayerPanelRequest request, object? loaded)
    {
        return new WGPlayerPanelRoundData(_history.Timeline(request.Subject.User).ToList());
    }

    public override async Task<WGPlayerPanelResult> RunAsync(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        switch (action)
        {
            case LoadLogs:
                return await LatestLogs(request);
            case OpenLogs:
                ShowLogs(request);
                return WGPlayerPanelResult.Ok(Loc.GetString("wg-player-panel-result-opened-logs", ("player", request.Subject.Username)));
            default:
                return await base.RunAsync(request, action, args);
        }
    }

    private void ShowLogs(WGPlayerPanelRequest request)
    {
        if (LogInvestigatorEui.TryOpenForPlayer(request.Viewer, request.Subject.User))
            return;

        var logs = new AdminLogsEui();
        _eui.OpenEui(logs, request.Viewer);
        logs.SetLogFilter(search: request.Subject.Username);
    }

    /// <summary>
    /// The player's newest entries of this round. Read from the database on its own thread: the log manager would sort
    /// the round's whole cache on the main one. Entries of the last few seconds may not be stored yet.
    /// </summary>
    private async Task<WGPlayerPanelResult> LatestLogs(WGPlayerPanelRequest request)
    {
        var query = new LogQuery { RoundId = _ticker.RoundId, Players = new[] { request.Subject.User.UserId } };
        var (rows, _, _) = await _db.GetInvestigatorLogsAsync(query, null, null, MaxLogs, false);
        if (!_panels.StillAllowed(request, this, LoadLogs))
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-no-permission"));

        return WGPlayerPanelResult.Ok(Loc.GetString("wg-player-panel-result-loaded-logs", ("player", request.Subject.Username))) with
        {
            Data = new WGPlayerPanelLogsData(rows.Select(row => new WGPlayerPanelLogEntry(row.Date, row.Message)).ToList()),
        };
    }
}
