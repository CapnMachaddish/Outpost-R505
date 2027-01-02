namespace Content.Shared.Symphony;

/// <summary>
/// The contract between this build and the SSymphony panel. Bump <see cref="ModuleVersion"/> whenever the status
/// field, the refusal keys, the use of the link ticket table, the feedback table, the census tables or the /symphony endpoints change;
/// the panel then says which half is behind.
/// </summary>
public static class SharedSymphony
{
    /// <summary>
    /// Reported as symphony_module in /status. The panel compares it with the version it was written against.
    /// Version 2 added /symphony/roles, the catalogue of whitelisted jobs, ghost roles and companies, and
    /// /symphony/roles/refresh, which makes the game re-read a player's rows for them. Version 3 added
    /// symphony_test_merges in /status: what a test merge build carries, from the stamp the workflow wrote. Version 4 added
    /// /symphony/hub, the hub switch: whether the server advertises itself, read and set while it runs. Version 5 added
    /// /symphony/players: who is connected, with character, job, state and ping, which /admin/info does not carry. Version 6 added
    /// symphony_round_duration and symphony_paused in /status: the round clock as the game keeps it, which stops while paused.
    /// Version 7 added /symphony/cvars: every registered CVar with its value, default and flags, and setting one while the
    /// server runs. Version 8 added player feedback: bug reports and suggestions in wolfgate_feedback_report, a table
    /// the panel reads, /symphony/feedback/status, which sets a report's status and tells its player in game, and
    /// /symphony/feedback/refresh, for after the panel has written a status itself. Version 9 added /symphony/lobby: the
    /// lobby's title screen art and music, picked from what the build ships or uploaded from the panel, shown at once,
    /// a notice box in the lobby, and /symphony/announce, a server announcement in everyone's chat. Version 10 added
    /// /symphony/commands: every console, Toolshed and client command with its description, help and the admin flags it
    /// needs, for the panel's staff handbook. Version 11 added /symphony/lobby/shenanigans, which sets a lobby shenanigan
    /// off for every client, and the list of them in /symphony/lobby. Version 12 added {"clear": true} there, which takes
    /// them all away. Version 13 added stealth to each player in /symphony/players, so the panel can count the staff on
    /// for players without giving a stealthed admin away. Version 16 added the census: wolfgate_census and
    /// wolfgate_census_response, which the panel reads, and /symphony/census, /symphony/census/delete. Version 19 added
    /// /symphony/logs: the server's own latest log lines, every level it logs at, for the panel's live server log (17 and
    /// 18 are kept for the character creator). Version 22 added /symphony/investigate/meta, the log types, impacts and
    /// categories by name, and /symphony/investigate/report, the log investigator's scripted reports for any round (20
    /// and 21 are kept for other work). Version 23 added /symphony/lobby/neon: the lobby title rule's settings (drift,
    /// glow, how often its random effects come, which effects may play), and setting one of its effects off for everyone.
    /// Version 24 added /symphony/lobby/letters: what a click on the lobby title's letters does, which reactions may come
    /// up at random and how often by themselves, and playing one, or clicking one letter, for everyone. Version 25 added
    /// /symphony/perf, the server second by second, and /symphony/perf/detail, what its time and entities go to.
    /// Version 26 added mentors: wolfgate_mentor and wolfgate_mentor_application, which the panel reads, /symphony/mentors
    /// (the roster, and grant, revoke, tier and restore), /symphony/mentors/refresh, /symphony/mentors/application (approve
    /// or deny) and /symphony/mentors/leaderboard.
    /// Version 27 added the
    /// guidebook: /symphony/guidebook/stats, /symphony/guidebook/ratings and
    /// /symphony/guidebook/misses, the guidebook category and guide_page in feedback reports, and the guidebook edit
    /// endpoints. Version 28 added /symphony/companies/action: locking, unlocking, warning, paying out and deleting
    /// a player company, and wolfgate_company_notice, which the panel reads. Version 29 added /symphony/lobby/fields:
    /// the size, colour, shadow and visibility of the title screen's text fields. Version 30 added /symphony/dials,
    /// /symphony/dials/history and /symphony/dials/undo: the settings the game marks for staff, changing them, and what was changed. Version 31 added /symphony/zones,
    /// /symphony/zones/load and /symphony/zones/act: the zones kept on disk, what load control holds back, and asking for more of that.
    /// Version 32 added /symphony/boards and /symphony/boards/act: pages for staff that the game describes and the panel draws.
    /// </summary>
    public const int ModuleVersion = 32; // WOLFGATE(Boards): 32 adds /symphony/boards

    /// <summary>
    /// Key of the one-time Discord link URL in a whitelist refusal's structured properties.
    /// </summary>
    public const string LinkKey = "symphony_link";
}
