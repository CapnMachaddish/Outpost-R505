# Mentors

A player-support tier between players and staff. Mentors are trusted players who answer gameplay questions through
Mentor Help; they have no moderation power and are not admins. This module holds the roster (its own table, not an
admin flag), the tiers (Trainee, Mentor, Senior Mentor), duty on and off, the 100-hour application and its checks,
mentor bans, the marks a mentor on duty shows, mentor chat, the staff Mentors tab and the commands.

Mentors are an entity system, not an admin flag or an IoC manager. `WGMentorSystem` loads a connecting player's
roster row, keeps active mentors and their duty in memory (a mentor may start every connection off duty, a client
setting), sends each client its status (`WGClientMentorSystem`) and everyone the on-duty count, and grants, revokes,
changes tier and restores, writing the row's history and a `WGMentor` admin log line. Staff use
`mentor list|grant|revoke|tier|restore` (Moderator); mentors use `mentor on|off`; anyone can run `mentorwho`. A grant
to a suspended or inactive mentor is refused (restore keeps their record), a grant straight to Mentor or Senior counts
as promoted then, and a grant of the tier they already have changes nothing. Turning `wg.mentor.enabled` off or on
tells every system that listens to mentor status, so Mentor Help lets go of claims.

Mentor chat is a chat channel (`MentorChat`, kept out of replays with the admin channels) for active mentors, on duty
or not, and staff with Adminhelp or Event: select Mentor in the chat box, start a line with `}`, or `msay <text>`.
The server side is `ChatManager.Mentors.cs`; the client works out who may select it in `ChatUIController.Mentors.cs`,
and `MentorsUIController` refreshes the chat box when a player's mentor status changes.

Marks: `WGMentorMarkTagSystem` puts `WGMentorMarkComponent` (tier, crown setting) on the body an on-duty mentor
controls, never a ghost or an antagonist (the mark would tie that character to a known mentor). It gives the examine line "They are a Mentor." (a chip on the examine card), the tier's crown
plate in the card's footer band beside the Wolfgate mark (`WGMentorSigil`), and the crown plate over the head
(`WGMentorIconSystem`, status icons `WGMentorIcon*`) unless the mentor turned it off in the mentor window
(`wg.mentor.show_crown`). Only players who turn on "Show Mentor Icons" in Options > Wolfgate > Interface see the crown
over heads (`wg.mentor.show_icons`, client-only, off by default). OOC and LOOC lines from an on-duty mentor carry an icon (`MentorIconTag`, Font Awesome) before the name, never inside
the wrap's markup or words (`MentorChatTag`). The plates
are drawn by `Tools/_WG/Mentors/gen_mentor_marks.py`: a low silver crown for Trainees, gold for Mentors, gold on an
olive plate for Seniors.

Guidebook: the Mentor Code of Conduct (`WGMentorCodeOfConduct`) and Managing Mentors for staff
(`WGMentorStaffGuide`), under "Getting Help".

Becoming a mentor: `WGMentorApplicationSystem`. Players open Mentoring in the Esc menu (`MentoringWindow`): progress
toward `wg.mentor.min_hours` of overall playtime, what stops them applying (`MentorEligibility`: hours, a ban in
force, a mentor ban, a ban in force at any time inside `wg.mentor.clean_days` or a Medium-or-worse note the player can
see from that time, the `wg.mentor.reapply_days` wait after a denial, revocation or resignation), the Code of Conduct,
and Apply for Mentor, which opens the five-question form (the first four answers required) in its own window
(`MentorApplicationWindow`) once nothing blocks them. The controller keeps the form for the session, so typed answers
survive closing it, and empties it once the application goes in. Bans count by user id, and role bans also by the
player's address and hardware id when the ban names nobody else; a Mentor Help mute counts like any ban.
`wg.mentor.application_mode` picks `auto` (Trainee at once), `review` (queued) or `hybrid` (at once on a spotless
record; queued otherwise; also any value it doesn't know, with a warning). Not spotless: minor notes, secret notes,
a pardoned ban in the window, an earlier revocation, or resigning while suspended. A secret note never blocks, so the
player never learns of it. Applying, reviewing and withdrawing run one at a time per player, and a review only
changes an application still pending, so a double submit makes one application and two reviewers can't both decide
one. Staff with Moderator review in the Mentors tab and see the concerns; Senior Mentors review in their mentor window,
see only that an application needs a Staff look, and can deny it but not approve it. Approving looks at the record
again; a reviewer can't decide their own application; a denial needs a reason (500 characters) the player sees on the
page, and a wait of 1 to 365 days (Senior Mentors up to the default). Granting a player from the roster settles a
waiting application. A player told nothing because they were away hears how it went at their next connection (the
client keeps `wg.mentor.review_seen`). Players reaching the hours are told once (`wg.mentor.eligible_noticed`).
Mentors resign there, inactive ones reactivate, applicants withdraw; Link Discord opens the panel's one-time link (once
per 10 s). Page builds are one at a time per player and a built page is sent again for 5 s.

Staff Testing: staff with Moderator (the flag `mentor grant` needs) see a section at the bottom of Mentoring to test
the screens. Join puts them on the roster at the tier picked at once (source `staff-test`, no notice), skipping the
hours, record, Discord and the application; a ban, mentor ban or suspension still stops it, and they're told in chat.
Leave deletes their roster row, history included, and withdraws any application waiting, so it leaves no resignation
or reapply wait and they can apply again at once. The server checks the flag again on each press, and both write a
`WGMentor` admin log line. Off the roster, they can also press Apply for Mentor past whatever the checklist says
blocks them; the application is stored as skipped (`requirements_skipped` in its record summary), logged, and goes
through `wg.mentor.application_mode` like a player's, and approving it later doesn't check those requirements again.

Roster upkeep (`WGMentorSystem.Upkeep.cs`): at round start and at connect, an active mentor away
`wg.mentor.inactive_days` goes inactive and one with a server ban or a mentor ban is suspended. The suspension lifts by
itself once no such ban is in force: at round start, at connect, or when they open Mentoring. Grant and Restore are
refused while a ban is in force. A Trainee is promoted to Mentor after each resolved or rated ticket, and in the
round-start sweep, once they have `wg.mentor.promote_tickets` resolved, `wg.mentor.promote_rating` of the rated ones
helpful and `wg.mentor.promote_days`, all counted from when they last became a Trainee, so a Staff demotion starts the
count again.

Bans (D5): role bans stored as `Mentor:Mentor` (a mentor ban: suspended at once, can't apply) and `Mentor:Help` (a
Mentor Help mute: no new tickets and no posts in an open one; the ahelp still works; a timed one ends on time, not at
round restart), without the `Job:` prefix. Placed from the Ban Panel's Mentor group or
`mentorban <player> <mentor|help> <minutes or 0> <reason>` (Ban), which refuses a second ban of the same kind.

Staff: the Mentors tab in the admin menu (`MentorStaffTab`, server side `WGMentorStaffSystem`) has the roster with
notes, the selected row's history, and tier, revoke, restore, notes and add-a-Mentor (Moderator); pending applications
(read with Adminhelp or Moderator, decided with Moderator; also in the Mentor Help window) as a list of cards, oldest first, with a name or number search, Needs Staff and Has Concerns filters and
a sort, where Review opens one in its own window with the answers, the record and Approve or Deny; stored tickets
searchable by number or player or mentor name with transcripts (Adminhelp or Moderator); and the leaderboard with
escalations and fallbacks. A part the viewer's flags don't allow says so. The panel's changes carry the panel user's
name into the history and the admin log.

Leaderboard (`MentorBoard`, `WGMentorBoardSystem`): this week, this month and all time, cached five minutes, in the
mentor window and the staff tab. It lists players on the roster now, and staff who answered as staff in the period.
The one holding the claim at close gets the resolve and everyone else who posted an assist, each once a ticket; a
ticket the asker ended after an answer counts as resolved. Ranked by helpful resolves, then resolves, then the faster
median first answer. The helpful count is shown to staff only; the rating share shows from five ratings, and below
that the server sends other mentors no rating numbers. Watches and critter visits are counted once a question from the
ticket's `watch` and `critter` rows. Reports per mentor aren't counted: a report isn't stored on the ticket.

Panel: `Content.Server/Symphony/SymphonyMentorsSystem.cs` (see the Symphony README).

## Data

- `wolfgate_mentor`: one row per player who has been a mentor, kept after they leave the roster so the `history`
  stays (Staff Testing's Leave deletes it). `tier` is `trainee`, `mentor` or `senior`; `state` is `active`, `inactive`
  or `suspended` while on the roster and `revoked` or `resigned` off it; `source` is `auto`, `staff`, `panel` or
  `staff-test`. `history` is a JSON list of changes (`at`, `by`, `what`, `why`, and `via` for the panel user's
  name); `what` is a code the client puts into words (`granted <tier>`, `tier <tier>`, `promoted mentor`, `suspended ban`, `suspended mentor-ban`, `restored`,
  `restored ban-ended`, `reactivated`, `inactive`, `revoked`, `resigned`). The SSymphony panel reads it and may write it.
- `wolfgate_mentor_application`: each application with its form answers and record check as JSON (counts, and
  `concerns` as codes: `minor_notes`, `secret_notes`, `pardoned_bans`, `revoked_before`, `resigned_while_suspended`;
  and for a Staff tester, `requirements_skipped` as codes: `hours`, `ban`, `mentor_ban`, `record`, `reapply`);
  `state` is `pending`, `approved` (by review, or settled by a grant), `auto_approved`, `denied` or `withdrawn` (by
  the player).

Read and written through `ServerDbManager.Mentors.cs`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/Mentors/BanManager.Mentors.cs`](BanManager.Mentors.cs)
- [`Content.Server/_WG/Mentors/ChatManager.Mentors.cs`](ChatManager.Mentors.cs)
- [`Content.Server/_WG/Mentors/Commands/MentorBanCommand.cs`](Commands/MentorBanCommand.cs)
- [`Content.Server/_WG/Mentors/Commands/MentorCommand.cs`](Commands/MentorCommand.cs)
- [`Content.Server/_WG/Mentors/Commands/MentorSayCommand.cs`](Commands/MentorSayCommand.cs)
- [`Content.Server/_WG/Mentors/Commands/MentorWhoCommand.cs`](Commands/MentorWhoCommand.cs)
- [`Content.Server/_WG/Mentors/MentorBoard.cs`](MentorBoard.cs)
- [`Content.Server/_WG/Mentors/MentorChatTag.cs`](MentorChatTag.cs)
- [`Content.Server/_WG/Mentors/MentorEligibility.cs`](MentorEligibility.cs)
- [`Content.Server/_WG/Mentors/MentorRows.cs`](MentorRows.cs)
- [`Content.Server/_WG/Mentors/ServerDbBase.Mentors.cs`](ServerDbBase.Mentors.cs)
- [`Content.Server/_WG/Mentors/ServerDbManager.Mentors.cs`](ServerDbManager.Mentors.cs)
- [`Content.Server/_WG/Mentors/WGMentorApplicationSystem.cs`](WGMentorApplicationSystem.cs)
- [`Content.Server/_WG/Mentors/WGMentorBoardSystem.cs`](WGMentorBoardSystem.cs)
- [`Content.Server/_WG/Mentors/WGMentorMarkTagSystem.cs`](WGMentorMarkTagSystem.cs)
- [`Content.Server/_WG/Mentors/WGMentorStaffSystem.cs`](WGMentorStaffSystem.cs)
- [`Content.Server/_WG/Mentors/WGMentorSystem.cs`](WGMentorSystem.cs)
- [`Content.Server/_WG/Mentors/WGMentorSystem.Upkeep.cs`](WGMentorSystem.Upkeep.cs)

### Shared

- [`Content.Shared/_WG/Mentors/MentorBans.cs`](../../../Content.Shared/_WG/Mentors/MentorBans.cs)
- [`Content.Shared/_WG/Mentors/MentorBoardEvents.cs`](../../../Content.Shared/_WG/Mentors/MentorBoardEvents.cs)
- [`Content.Shared/_WG/Mentors/MentorCVars.cs`](../../../Content.Shared/_WG/Mentors/MentorCVars.cs)
- [`Content.Shared/_WG/Mentors/MentorEvents.cs`](../../../Content.Shared/_WG/Mentors/MentorEvents.cs)
- [`Content.Shared/_WG/Mentors/MentorPageEvents.cs`](../../../Content.Shared/_WG/Mentors/MentorPageEvents.cs)
- [`Content.Shared/_WG/Mentors/MentorStaffEvents.cs`](../../../Content.Shared/_WG/Mentors/MentorStaffEvents.cs)
- [`Content.Shared/_WG/Mentors/WGMentorMarkComponent.cs`](../../../Content.Shared/_WG/Mentors/WGMentorMarkComponent.cs)
- [`Content.Shared/_WG/Mentors/WGMentorMarkSystem.cs`](../../../Content.Shared/_WG/Mentors/WGMentorMarkSystem.cs)

### Client

- [`Content.Client/_WG/Mentors/BanPanel.Mentors.cs`](../../../Content.Client/_WG/Mentors/BanPanel.Mentors.cs)
- [`Content.Client/_WG/Mentors/ChatUIController.Mentors.cs`](../../../Content.Client/_WG/Mentors/ChatUIController.Mentors.cs)
- [`Content.Client/_WG/Mentors/MentorApplicationReviewWindow.cs`](../../../Content.Client/_WG/Mentors/MentorApplicationReviewWindow.cs)
- [`Content.Client/_WG/Mentors/MentorApplicationsControl.cs`](../../../Content.Client/_WG/Mentors/MentorApplicationsControl.cs)
- [`Content.Client/_WG/Mentors/MentorApplicationWindow.cs`](../../../Content.Client/_WG/Mentors/MentorApplicationWindow.cs)
- [`Content.Client/_WG/Mentors/MentorBoardControl.cs`](../../../Content.Client/_WG/Mentors/MentorBoardControl.cs)
- [`Content.Client/_WG/Mentors/MentorIconTag.cs`](../../../Content.Client/_WG/Mentors/MentorIconTag.cs)
- [`Content.Client/_WG/Mentors/MentoringUIController.cs`](../../../Content.Client/_WG/Mentors/MentoringUIController.cs)
- [`Content.Client/_WG/Mentors/MentoringWindow.cs`](../../../Content.Client/_WG/Mentors/MentoringWindow.cs)
- [`Content.Client/_WG/Mentors/MentorStaffTab.cs`](../../../Content.Client/_WG/Mentors/MentorStaffTab.cs)
- [`Content.Client/_WG/Mentors/MentorsUIController.cs`](../../../Content.Client/_WG/Mentors/MentorsUIController.cs)
- [`Content.Client/_WG/Mentors/MentorUi.cs`](../../../Content.Client/_WG/Mentors/MentorUi.cs)
- [`Content.Client/_WG/Mentors/WGClientMentorPageSystem.cs`](../../../Content.Client/_WG/Mentors/WGClientMentorPageSystem.cs)
- [`Content.Client/_WG/Mentors/WGClientMentorSystem.cs`](../../../Content.Client/_WG/Mentors/WGClientMentorSystem.cs)
- [`Content.Client/_WG/Mentors/WGInterfaceTab.Mentors.cs`](../../../Content.Client/_WG/Mentors/WGInterfaceTab.Mentors.cs)
- [`Content.Client/_WG/Mentors/WGMentorIconSystem.cs`](../../../Content.Client/_WG/Mentors/WGMentorIconSystem.cs)
- [`Content.Client/_WG/Mentors/WGMentorSigil.cs`](../../../Content.Client/_WG/Mentors/WGMentorSigil.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/Mentors/MentorApplicationTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Mentors/MentorApplicationTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Mentors/MentorBanTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Mentors/MentorBanTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Mentors/MentorChatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Mentors/MentorChatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Mentors/MentorDbTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Mentors/MentorDbTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Mentors/MentorIconTagTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Mentors/MentorIconTagTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Mentors/MentorMarksTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Mentors/MentorMarksTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Mentors/MentorReviewTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Mentors/MentorReviewTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Mentors/MentorRosterTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Mentors/MentorRosterTest.cs)
- [`Content.IntegrationTests/Tests/_WG/Mentors/MentorStaffBypassTest.cs`](../../../Content.IntegrationTests/Tests/_WG/Mentors/MentorStaffBypassTest.cs)

### Unit tests

- [`Content.Tests/_WG/Mentors/MentorBoardRulesTest.cs`](../../../Content.Tests/_WG/Mentors/MentorBoardRulesTest.cs)
- [`Content.Tests/_WG/Mentors/MentorChatTagTest.cs`](../../../Content.Tests/_WG/Mentors/MentorChatTagTest.cs)
- [`Content.Tests/_WG/Mentors/MentorEligibilityRulesTest.cs`](../../../Content.Tests/_WG/Mentors/MentorEligibilityRulesTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/Mentors/guidebook.yml`](../../../Resources/Prototypes/_WG/Mentors/guidebook.yml)
- [`Resources/Prototypes/_WG/Mentors/status_icons.yml`](../../../Resources/Prototypes/_WG/Mentors/status_icons.yml)

### Localization

- [`Resources/Locale/en-US/_WG/Mentors/mentors.ftl`](../../../Resources/Locale/en-US/_WG/Mentors/mentors.ftl)

### Textures

- [`Resources/Textures/_WG/Mentors/mentor_mark.rsi/`](../../../Resources/Textures/_WG/Mentors/mentor_mark.rsi/)

### Guidebook

- [`Resources/ServerInfo/_WG/Mentors/Guidebook/CodeOfConduct.md`](../../../Resources/ServerInfo/_WG/Mentors/Guidebook/CodeOfConduct.md)
- [`Resources/ServerInfo/_WG/Mentors/Guidebook/Staff.md`](../../../Resources/ServerInfo/_WG/Mentors/Guidebook/Staff.md)

### Tools

- [`Tools/_WG/Mentors/gen_mentor_marks.py`](../../../Tools/_WG/Mentors/gen_mentor_marks.py)

## Non-modular edits

- [`Content.Client/Administration/UI/AdminMenuWindow.xaml`](../../../Content.Client/Administration/UI/AdminMenuWindow.xaml)
  - xmlns:mentors for the Mentors tab
  - the staff Mentors tab
- [`Content.Client/Administration/UI/AdminMenuWindow.xaml.cs`](../../../Content.Client/Administration/UI/AdminMenuWindow.xaml.cs)
- [`Content.Client/Administration/UI/BanPanel/BanPanel.xaml.cs`](../../../Content.Client/Administration/UI/BanPanel/BanPanel.xaml.cs): mentor ban and Mentor Help mute boxes
- [`Content.Client/Chat/Managers/ChatManager.cs`](../../../Content.Client/Chat/Managers/ChatManager.cs): mentor chat
- [`Content.Client/Options/UI/EscapeMenu.xaml`](../../../Content.Client/Options/UI/EscapeMenu.xaml): the Mentoring page, to apply or manage being a Mentor
- [`Content.Client/UserInterface/Systems/Chat/ChatUIController.cs`](../../../Content.Client/UserInterface/Systems/Chat/ChatUIController.cs): mentors and staff see / filter mentor chat
- [`Content.Client/UserInterface/Systems/Chat/Controls/ChannelFilterPopup.xaml.cs`](../../../Content.Client/UserInterface/Systems/Chat/Controls/ChannelFilterPopup.xaml.cs)
- [`Content.Client/UserInterface/Systems/Chat/Controls/ChannelSelectorButton.cs`](../../../Content.Client/UserInterface/Systems/Chat/Controls/ChannelSelectorButton.cs)
- [`Content.Client/UserInterface/Systems/Chat/Controls/ChannelSelectorPopup.cs`](../../../Content.Client/UserInterface/Systems/Chat/Controls/ChannelSelectorPopup.cs)
- [`Content.Client/UserInterface/Systems/EscapeMenu/EscapeUIController.cs`](../../../Content.Client/UserInterface/Systems/EscapeMenu/EscapeUIController.cs): the Mentoring page in the game menu
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - the mentor roster and applications to join it
  - defaults for rows the panel writes, applications listed by player
- [`Content.Server/Administration/Managers/BanManager.cs`](../../Administration/Managers/BanManager.cs)
  - mentor bans aren't jobs
  - mentor bans keep their own prefix
  - a mentor ban suspends the mentor at once
- [`Content.Server/Administration/Managers/IBanManager.cs`](../../Administration/Managers/IBanManager.cs): a timed mute ends mid-round
- [`Content.Server/Chat/Managers/ChatManager.cs`](../../Chat/Managers/ChatManager.cs)
  - mentor chat
  - mentor tag on OOC
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs): mentor tag on LOOC
- [`Content.Shared.Database/LogType.cs`](../../../Content.Shared.Database/LogType.cs): mentor roster, duty and ban actions
- [`Content.Shared/Chat/ChatChannel.cs`](../../../Content.Shared/Chat/ChatChannel.cs)
  - mentor chat
  - keep mentor chat out of replays too
- [`Content.Shared/Chat/ChatChannelExtensions.cs`](../../../Content.Shared/Chat/ChatChannelExtensions.cs): mentor chat tint
- [`Content.Shared/Chat/ChatSelectChannel.cs`](../../../Content.Shared/Chat/ChatSelectChannel.cs): mentor chat
- [`Content.Shared/Chat/SharedChatSystem.cs`](../../../Content.Shared/Chat/SharedChatSystem.cs): mentor chat

<!-- WOLFGATE-GENERATED END -->
