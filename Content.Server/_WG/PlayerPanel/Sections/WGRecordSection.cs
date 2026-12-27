using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration.Notes;
using Content.Server.Database;
using Content.Server.Players.JobWhitelist;
using Content.Shared._WG.PlayerPanel;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles;
using Robust.Server.Console;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.PlayerPanel.Sections;

/// <summary>
/// What is on file about a player: notes, bans, whitelists, playtime and the handover note. Writing a note or a ban opens
/// the window that has always done it.
/// </summary>
public sealed partial class WGRecordSection : WGPlayerPanelSection
{
    [Dependency] private IAdminNotesManager _notes = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IServerConsoleHost _console = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private JobWhitelistManager _whitelists = default!;
    [Dependency] private WGPlayerPanelHistorySystem _history = default!;
    [Dependency] private WGPlayerPanelSystem _panels = default!;

    public const string OpenNotes = "OpenNotes";
    public const string OpenBans = "OpenBans";
    public const string Ban = "Ban";
    public const string Kick = "Kick";
    public const string OpenWhitelists = "OpenWhitelists";
    public const string AddWhitelist = "AddWhitelist";
    public const string RemoveWhitelist = "RemoveWhitelist";
    public const string SetHandover = "SetHandover";

    /// <summary>Notes and bans listed, the newest first. Their own windows have all of them.</summary>
    private const int MaxEntries = 8;
    private const int MaxTrackers = 6;

    public override string Id => WGPlayerPanelIds.Record;
    public override LocId Name => "wg-player-panel-section-record";
    public override string Icon => "folder-open";
    public override AdminFlags Flags => AdminFlags.Admin;
    public override int Order => 900;
    public override WGPlayerPanelWorks Works => WGPlayerPanelWorks.Account;

    public override IReadOnlyList<WGPlayerPanelAction> Actions { get; } = new WGPlayerPanelAction[]
    {
        new(OpenNotes, "wg-player-panel-open-notes", AdminFlags.ViewNotes) { Quiet = true },
        new(OpenBans, "wg-player-panel-open-bans", AdminFlags.Ban) { Quiet = true },
        new(Ban, "wg-player-panel-ban", AdminFlags.Ban) { Quiet = true },
        new(Kick, "wg-player-panel-kick", AdminFlags.Moderator) { Warning = "wg-player-panel-kick-warning" },
        new(OpenWhitelists, "wg-player-panel-open-whitelists", AdminFlags.Whitelist) { Quiet = true },
        new(AddWhitelist, "wg-player-panel-add-whitelist", AdminFlags.Whitelist),
        new(RemoveWhitelist, "wg-player-panel-remove-whitelist", AdminFlags.Ban),
        new(SetHandover, "wg-player-panel-set-handover", AdminFlags.Admin) { Impact = LogImpact.Low },
    };

    /// <summary>What the database says, and when each ban listed ends: one can run out while the tab is open.</summary>
    private sealed class Stored
    {
        public readonly WGPlayerPanelRecordData Data = new();
        public readonly List<DateTimeOffset> BanEnds = new();
        public readonly List<DateTimeOffset> RoleBanEnds = new();
    }

    public override async Task<object?> Load(WGPlayerPanelRequest request)
    {
        var user = request.Subject.User;
        var seesBans = request.Has(AdminFlags.Ban);

        // Asked for at the same time, then waited for one by one.
        var playtimes = _db.GetPlayTimes(user);
        var remarks = _notes.CanView(request.Viewer) ? _notes.GetAllAdminRemarks(user) : null;
        var bans = seesBans ? _db.GetServerBansAsync(null, user, null, null) : null;
        var roleBans = seesBans ? _db.GetServerRoleBansAsync(null, user, null, null) : null;
        var global = seesBans || request.Has(AdminFlags.Whitelist) ? _db.GetWhitelistStatusAsync(user) : null;
        var jobs = request.Has(AdminFlags.Whitelist) ? _db.GetJobWhitelists(user) : null;

        var stored = new Stored();
        var data = stored.Data;
        foreach (var time in (await playtimes).OrderByDescending(time => time.TimeSpent).Take(MaxTrackers))
        {
            data.Playtime.Add(new WGPlayerPanelPlaytime(TrackerName(time.Tracker), time.TimeSpent));
        }

        if (remarks != null)
        {
            // Bans come with the remarks as well; they are listed on their own.
            var notes = (await remarks).Where(remark => remark is not ServerBanNoteRecord && remark is not ServerRoleBanNoteRecord).ToList();
            data.NotesTotal = notes.Count;
            data.Notes = notes.OrderByDescending(note => note.CreatedAt)
                .Take(MaxEntries)
                .Select(note => new WGPlayerPanelRecordEntry(note.CreatedAt.UtcDateTime, note.Message, note.CreatedBy?.LastSeenUserName ?? string.Empty, true))
                .ToList();
        }

        if (bans != null)
        {
            var list = await bans;
            data.BansTotal = list.Count;
            data.Bans = new List<WGPlayerPanelRecordEntry>();
            foreach (var ban in list.OrderByDescending(ban => ban.BanTime).Take(MaxEntries))
            {
                data.Bans.Add(new WGPlayerPanelRecordEntry(ban.BanTime.UtcDateTime, ban.Reason, await NameOf(ban.BanningAdmin), true));
                stored.BanEnds.Add(EndOf(ban.Unban != null, ban.ExpirationTime));
            }
        }

        if (roleBans != null)
        {
            // A ban from a department is one ban for each role, all with the same time.
            var groups = (await roleBans).GroupBy(ban => ban.BanTime).OrderByDescending(group => group.Key).ToList();
            data.RoleBansTotal = groups.Count;
            data.RoleBans = new List<WGPlayerPanelRecordEntry>();
            foreach (var group in groups.Take(MaxEntries))
            {
                var first = group.First();
                var roles = string.Join(", ", group.Select(ban => RoleName(ban.Role)));
                data.RoleBans.Add(new WGPlayerPanelRecordEntry(
                    group.Key.UtcDateTime,
                    Loc.GetString("wg-player-panel-role-ban", ("roles", roles), ("reason", first.Reason)),
                    await NameOf(first.BanningAdmin),
                    true));
                stored.RoleBanEnds.Add(group.Max(ban => EndOf(ban.Unban != null, ban.ExpirationTime)));
            }
        }

        if (global != null)
            data.Whitelisted = await global;

        if (jobs != null)
            data.JobWhitelists = (await jobs).Count;

        return stored;
    }

    public override WGPlayerPanelData GetData(WGPlayerPanelRequest request, object? loaded)
    {
        // The database part is this viewer's own copy; the round's part is read each time.
        var stored = loaded as Stored ?? new Stored();
        var data = stored.Data;
        MarkRunning(data.Bans, stored.BanEnds, request.Now);
        MarkRunning(data.RoleBans, stored.RoleBanEnds, request.Now);
        var handover = _history.Handover(request.Subject.User);
        data.Handover = handover?.Text ?? string.Empty;
        data.HandoverBy = handover?.By ?? string.Empty;
        return data;
    }

    public override async Task<WGPlayerPanelResult> RunAsync(WGPlayerPanelRequest request, string action, WGPlayerPanelArgs? args)
    {
        var user = request.Subject.User;
        var name = request.Subject.Username;
        switch (action)
        {
            case OpenNotes:
                await _notes.OpenEui(request.Viewer, user);
                return Ok("wg-player-panel-result-opened-notes", name);
            case OpenBans:
                _console.ExecuteCommand(request.Viewer, $"banlist \"{user}\"");
                return Ok("wg-player-panel-result-opened-bans", name);
            case Ban:
                _console.ExecuteCommand(request.Viewer, $"banpanel \"{user}\"");
                return Ok("wg-player-panel-result-opened-ban", name);
            case OpenWhitelists:
                _console.ExecuteCommand(request.Viewer, $"jobwhitelists \"{user}\"");
                return Ok("wg-player-panel-result-opened-whitelists", name);
            case AddWhitelist:
                return await SetWhitelist(request, action, true);
            case RemoveWhitelist:
                return await SetWhitelist(request, action, false);
            case Kick:
                if (!_player.TryGetSessionById(user, out var session))
                    return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-not-online", ("player", name)));

                session.Channel.Disconnect(Loc.GetString("wg-player-panel-kicked"));
                return Ok("wg-player-panel-result-kicked", name);
            case SetHandover when args is WGPlayerPanelTextArgs { Text: { } text }:
                var old = _history.Handover(user)?.Text ?? string.Empty;
                _history.SetHandover(user, text, request.Viewer.Name);
                var now = _history.Handover(user)?.Text ?? string.Empty;
                return WGPlayerPanelResult.Ok(
                    Loc.GetString(now.Length > 0 ? "wg-player-panel-result-handover" : "wg-player-panel-result-handover-gone", ("player", name)),
                    $"handover note from \"{old}\" to \"{now}\"");
            default:
                return await base.RunAsync(request, action, args);
        }
    }

    private async Task<WGPlayerPanelResult> SetWhitelist(WGPlayerPanelRequest request, string action, bool on)
    {
        var user = request.Subject.User;
        var name = request.Subject.Username;
        var whitelisted = await _db.GetWhitelistStatusAsync(user);
        if (!_panels.StillAllowed(request, this, action))
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-no-permission"));

        if (whitelisted == on)
            return WGPlayerPanelResult.Fail(Loc.GetString(on ? "wg-player-panel-result-whitelisted-already" : "wg-player-panel-result-whitelisted-not", ("player", name)));

        if (!await _whitelists.WGSetGlobalWhitelist(user, on))
            return WGPlayerPanelResult.Fail(Loc.GetString("wg-player-panel-result-whitelist-failed", ("player", name)));

        return WGPlayerPanelResult.Ok(
            Loc.GetString(on ? "wg-player-panel-result-whitelisted" : "wg-player-panel-result-unwhitelisted", ("player", name)),
            $"global whitelist from {!on} to {on}");
    }

    /// <summary>When a ban stops counting: it already has if somebody lifted it, and never does without an end.</summary>
    public static DateTimeOffset EndOf(bool lifted, DateTimeOffset? ends)
    {
        return lifted ? DateTimeOffset.MinValue : ends ?? DateTimeOffset.MaxValue;
    }

    private static void MarkRunning(List<WGPlayerPanelRecordEntry>? bans, List<DateTimeOffset> ends, DateTimeOffset now)
    {
        if (bans == null)
            return;

        for (var i = 0; i < bans.Count; i++)
        {
            bans[i] = bans[i] with { Running = ends[i] > now };
        }
    }

    /// <summary>The username of the staff member behind an entry; empty for one the server made.</summary>
    private async Task<string> NameOf(NetUserId? staff)
    {
        if (staff is not { } user)
            return string.Empty;

        if (_player.TryGetSessionById(user, out var session))
            return session.Name;

        return (await _db.GetPlayerRecordByUserId(user))?.LastSeenUserName ?? string.Empty;
    }

    /// <summary>The name of a banned role. A job is stored as "Job:Id".</summary>
    private string RoleName(string role)
    {
        var id = role[(role.IndexOf(':') + 1)..];
        return _proto.TryIndex<JobPrototype>(id, out var job) ? job.LocalizedName : id;
    }

    private string TrackerName(string tracker)
    {
        if (tracker == PlayTimeTrackingShared.TrackerOverall)
            return Loc.GetString("wg-player-panel-playtime-overall");

        foreach (var job in _proto.EnumeratePrototypes<JobPrototype>())
        {
            if (job.PlayTimeTracker == tracker)
                return job.LocalizedName;
        }

        return tracker;
    }

    private static WGPlayerPanelResult Ok(string text, string name)
    {
        return WGPlayerPanelResult.Ok(Loc.GetString(text, ("player", name)));
    }
}
