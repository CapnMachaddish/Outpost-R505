using System.Globalization;
using System.Linq;
using Content.Shared._WG.PlayerPanel;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel.Sections;

/// <summary>The This Round tab: what happened to the player, newest first, and their latest log entries.</summary>
public sealed class WGRoundControl : WGPlayerPanelSectionControl
{
    /// <summary>Timeline entries shown until the viewer asks for all.</summary>
    private const int Latest = 8;

    private readonly WGPanelLines _timeline = new(2, WGPlayerPanelSizes.Time);
    private readonly WGPanelLines _logs = new(4, WGPlayerPanelSizes.Time);
    private readonly Button _all;
    private readonly WGPanelBlock _timelineBlock;
    private WGPanelBlock? _logsBlock;

    private List<WGPlayerPanelTimelineEntry>? _entries;
    private bool _showAll;
    private bool _otherPlayer;

    public override string Id => WGPlayerPanelIds.Round;

    /// <summary>The lines, for tests.</summary>
    public WGPanelLines Timeline => _timeline;
    public WGPanelLines Logs => _logs;

    public WGRoundControl()
    {
        _all = MakeButton(string.Empty, null, _ =>
        {
            _showAll = !_showAll;
            ShowTimeline();
        });
        _timelineBlock = Block(Loc.GetString("wg-player-panel-heading-timeline"), _all);
        _timelineBlock.AddChild(_timeline);
    }

    protected override void Build()
    {
        AddChild(_timelineBlock);
        _logsBlock = Block(Loc.GetString("wg-player-panel-heading-logs"), ActionButton("LoadLogs", "rotate"), ActionButton("OpenLogs", "magnifying-glass"));
        _logsBlock.AddChild(_logs);
        AddChild(_logsBlock);
        ShowLogs(null);
    }

    protected override void SubjectChanged()
    {
        // The last player's lines stay, dimmed, until the first data of this one.
        _otherPlayer = true;
    }

    protected override void Show(WGPlayerPanelData data)
    {
        if (_otherPlayer)
        {
            _otherPlayer = false;
            _showAll = false;
            _entries = null;
            ShowLogs(null);
        }

        switch (data)
        {
            case WGPlayerPanelLogsData logs:
                ShowLogs(logs.Logs);
                break;
            case WGPlayerPanelRoundData round when _entries == null || !_entries.SequenceEqual(round.Timeline):
                _entries = round.Timeline;
                ShowTimeline();
                break;
        }
    }

    private void ShowTimeline()
    {
        var entries = _entries ?? new List<WGPlayerPanelTimelineEntry>();
        _timelineBlock.Count = entries.Count.ToString();
        _all.Visible = entries.Count > Latest;
        if (WGPlayerPanelParts.FaceOf(_all) is { } face)
            face.Text.Text = _showAll ? Loc.GetString("wg-player-panel-timeline-latest") : Loc.GetString("wg-player-panel-timeline-all", ("count", entries.Count));

        _timeline.RemoveAllChildren();
        if (entries.Count == 0)
        {
            _timeline.AddChild(Note(Loc.GetString("wg-player-panel-timeline-none")));
            return;
        }

        _timeline.AddChild(WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-caption-round-time"), WGPanelStyle.Small));
        // Sent oldest first.
        for (var i = entries.Count - 1; i >= 0 && (_showAll || entries.Count - i <= Latest); i--)
        {
            var entry = entries[i];
            var (icon, color) = entry.Kind switch
            {
                WGPlayerPanelMoment.Joined => ("arrow-right-to-bracket", WGPanelStyle.Muted),
                WGPlayerPanelMoment.Left => ("arrow-right-from-bracket", WGPanelStyle.Muted),
                WGPlayerPanelMoment.Died => ("skull", WGPanelStyle.Danger),
                WGPlayerPanelMoment.Revived => ("heart-pulse", WGPanelStyle.Good),
                WGPlayerPanelMoment.Ship => ("rocket", WGPanelStyle.Muted),
                WGPlayerPanelMoment.Staff => ("user-shield", WGPanelStyle.Accent),
                _ => ("user", WGPanelStyle.Muted),
            };
            _timeline.AddChild(WGPlayerPanelParts.TimeLine(
                entry.Time.ToString("hh\\:mm\\:ss", CultureInfo.InvariantCulture),
                Loc.GetString($"wg-player-panel-moment-{entry.Kind.ToString().ToLowerInvariant()}-line", ("text", entry.Text)),
                icon,
                color));
        }
    }

    /// <summary>
    /// The log entries the viewer asked for; null before that. They stay until they ask again or open somebody else.
    /// </summary>
    private void ShowLogs(List<WGPlayerPanelLogEntry>? logs)
    {
        _logs.RemoveAllChildren();
        if (_logsBlock != null)
            _logsBlock.Count = logs?.Count.ToString();

        if (logs is not { Count: > 0 })
        {
            _logs.AddChild(Note(Loc.GetString(logs == null ? "wg-player-panel-logs-not-loaded" : "wg-player-panel-logs-none")));
            return;
        }

        _logs.AddChild(WGPlayerPanelParts.Label(Loc.GetString("wg-player-panel-caption-clock"), WGPanelStyle.Small));
        foreach (var log in logs)
        {
            _logs.AddChild(WGPlayerPanelParts.TimeLine(log.When.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture), log.Text));
        }
    }
}
