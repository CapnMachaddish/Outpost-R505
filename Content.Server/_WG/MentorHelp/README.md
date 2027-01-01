# MentorHelp

Mentor Help: a ticket a player opens for a "how do I...?" question, answered by mentors on duty. A player has one
open ticket at a time; mentors claim, hand on, escalate to staff and resolve it, and the player rates it after. An
unclaimed ticket falls back to staff as a Gameplay ahelp. Players reach it from the menu bar, the lobby, Shift+F1,
`mhelp` and the how-to topic in Admin Help; staff can send an ahelp over to it.

`WGMentorHelpSystem` holds the round's tickets in memory and writes each message and state change to the database in
the background (`MentorTicket.Writes`). Closed tickets stay until the round ends (the latest 100). A player may reopen
or rate a closed one for 10 minutes; after that it is archived: it leaves the queue of responders who neither held nor
wrote in it (staff keep it), and the asker's window goes back to the question form, with it among their earlier
questions (`WGMentorHelpPlayerStateEvent.History`, the latest 20). A reconnect, or Mentor status lost and regained,
sends the player all of this again. Responders are on-duty mentors (from `WGMentorSystem` in the `Mentors`
module) and staff with Adminhelp or Event. A ticket marked as about a secret role reaches only mentors out of the
round (no body, or a ghost whose character is dead), and staff; mentors see it under "Someone (secret role)", never
the character's name. Names follow decision D6: the asker sees responders only as "Mentor 1", "Mentor 2" and so on,
numbered by first reply for the life of the question. Staff show as "Staff 3" instead if they ticked Show Me as Staff
to Askers (`wg.mentor.show_staff`, taken when a line is sent, never in stealth). Responders see the asker only by
character name (the one played, or the one selected in the lobby), and staff see both. A
responder's first post claims an unclaimed ticket. Only staff resolve a ticket nobody answered. The fallback puts the
player's question, tagged `(MENTOR #n)`, into their ahelp as a Gameplay issue through
`BwoinkSystem.SendFromMentorHelp` (a partial here). Players can also use `mhelp <question>`.

Claims don't go stale: a claimer who leaves the player waiting for a reply for `wg.mentor.claim_minutes` (10) loses
the claim and the question goes back to the queue (an unanswered one gets a fresh fallback window); so does one held
by a mentor who goes off duty, disconnects, enters the round on a secret ticket, or is switched off with
`wg.mentor.enabled`, and a reopened ticket whose claimer can no longer answer it.

Load: every client request is counted against `wg.mentor.rate_limit_*` (10 in 10 s), and typing marks and refreshes
against `wg.mentor.typing_rate_limit_*` (20 in 10 s); staff aren't limited. A ticket holds at most 200 lines. A
responder who already has a ticket gets a new line on its own (`WGMentorHelpTicketLineEvent`), and typing goes out as
`WGMentorHelpTypingEvent`, not as the whole ticket. Refused posts say why (empty, too long, full).

On the client, `WGClientMentorHelpSystem` holds what the server sends, and `MentorHelpUIController` opens
`MentorHelpWindow` from the menu bar button, the lobby menu and Shift+F1 (`WGMentorHelpKeys`). Its tabs: the player's
own question (ask with a topic and the secret-role box, reply, end, rate, reopen); for responders, the queue; for
mentors and staff, History (below) and Settings (duty, starting off duty, the crown, the sound, showing as Staff).
Beside a closed question, Ask Something Else in the right column shows the new-question form alone, with Back to return to the last question until the new
one is sent. Under the question or the form, Earlier Questions lists the player's other questions this round, each a
row that opens to its conversation (`MentorHelpWindow.Earlier.cs`). In the queue, mentors claim, unclaim,
take over with a note, hand a question to another responder picked from those who can answer it (Staff in stealth are listed to Staff only), mark it answered,
send it to staff, reply, and reopen once a question they marked answered. The asker reopens a question closed in the
last 10 minutes (answered, ended or idle) with Reopen or just by replying to it, unless Mentor Help is off or they are
locked out of it; a reply that can't reopen says so. A reopened question can be rated again, and one marked answered
that idles out after a reopen still counts as answered. Staff can do all of that on any ticket, including one another mentor holds, and reopen any
ticket closed in the last 10 minutes but for the round's end. A responder's own question is listed in their queue,
marked as theirs, so they see it is open, but only someone else can answer it (`CanList` against `CanSee`). The
menu button turns red when a reply, a new question or a notice arrives while the window is closed; only a hand-off
from the ahelp (staff moving the player's question there, or a refused question the player sent from the ahelp) or a
Mentor's request to visit opens it. The window is kept when closed, so drafts and the selected ticket stay. Text sent
from the window stays in its box until the server's update shows it arrived, so a refusal doesn't lose it, and times
shown (waiting, reopen) are measured against the server's clock, sent with each update.

What makes the sound also writes a chat line with an `[Open Question]` link (`MentorHelpUIController.Chat.cs`,
`MentorHelpLinkTag`): in Mentor Chat for responders, in the Server channel for the player whose question it is. A
question already on screen gets no line.

The window is laid out like the staff ticket panel (`AHelpTicketsControl`). In the queue, the questions are on the
left, searchable by name or #number, with Mine, Waiting and Closed filters, grouped Waiting, Claimed by You, Claimed by
Others, Asked by You and Closed; a closed one says whether the asker rated it helpful. The conversation is in the middle as chat bubbles (`MentorChatView`, the ticket
panel's bubble rows), with the reply box and the canned answers, Guidebook and Edit buttons under it. The column on
the right has the question's number, state, asker and tags, then the actions: buttons that don't apply are disabled,
and the Hand Over, Take Over and Visit sections show only where they can apply. The asker's tab has the same chat
with their actions, the rating and the visit prompt in a column on the right. The asker writes the question and
their replies in the chat composer's editor (`WGComposer`, from ChatInput): Enter sends, Shift+Enter starts a new line,
and a counter shows the letters left. Buttons that can't be undone (I'm Done, Report This Mentor, Mark Answered,
Send to Staff, deleting a canned answer) are `WGWarnButton`s.

History (`WGMentorHelpHistorySystem`, `MentorHistoryControl`) lists stored tickets newest first, 50 to a page with
Load More, in the queue's layout: the list on the left, the picked ticket's conversation in the middle, its details on
the right. Staff see every ticket. A Mentor sees the tickets they held last, wrote in or visited, and their own
questions; spoiler-safe ones only while out of the round, as in the queue, and always under "Someone (secret
role)". Names follow D6 as in the live conversation: Mentors get askers by character name only, and their own question
shows responders as "Mentor". The search takes a ticket number ("#12" for the number alone), part of a character name,
a responder's username (staff: anyone's), and from three letters, words in the messages. The numbers are the stored
ones the staff Mentors tab shows, not the round's. The search runs in the database (`SearchMentorTicketsAsync`): the
text part is a case-insensitive substring match (`lower(text) LIKE`), a scan of the message table, so its cost is
bounded by the transcript retention (`wg.mentor.transcript_days`, after which the text is cleared) and the page size.
Requests count against the Mentor Help rate limit, and each player has at most one search and one transcript being
fetched at a time; more are dropped until it is done.

Every Mentor Help admin log entry starts "Mentor Help:" and names whoever acted with their role (Staff, Trainee
Mentor, Mentor, Senior Mentor, or the asker), and carries their session, so it shows when the logs are filtered by
player. Roster entries (duty, grant, tier, revoke, restore, resign, promotion, applications) start "Mentor roster:"
and carry the session of each player named who is online.

Helping the player find answers:

- As a player types a question, up to three guidebook pages whose names match it are offered
  (`MentorGuideLinks.Suggest`).
- Askers and Mentors link a guidebook page or a setting with the Guidebook and Setting buttons under their text box, which
  open the staff panel's pickers. The message carries a `{guide:ENTRYID}` or `{setting:KEY}` token, which every window
  shows as a clickable link (the ticket panel's `WGGuideLinkTag` and `WGSettingLinkTag`). Tokens are plain text, so they
  survive the server's markup strip; Discord and ahelp copies show them as typed.
- Canned answers (`WGMentorHelpCannedSystem`, `wolfgate_mentor_canned`) are inserted from a searchable list under a ticket;
  Senior Mentors and staff with Adminhelp add, change and delete them there. There are at most 100, and a guidebook
  page is checked to exist.
- Typing shows in the queue and under the conversation, on both sides, renewed while typing, and lapses after 10
  seconds without.
- A sound plays on a reply to the player's own question. Responders hear a new question (or one back in the queue)
  and new lines in tickets they hold or wrote in, unless they turn it off (`wg.mentor.sound`).

With the Admin Help:

- Players: both ahelp windows (the ticket window and the older one) show how many Mentors are on duty with an Ask a
  Mentor button (`MentorHelpAHelpHeader`). Text sent under the How Do I…? topic is sent to Mentor Help as the
  player's question, or added to the one they have open, and Mentor Help opens; the ahelp form stays as it was and
  is cleared once the question went. Text too long for Mentor Help stays in the form and waits in Mentor Help's
  question box with the reason, and a question the server refuses is put back in that box
  (`AHelpUIController.MentorHelp.cs`, `MentorHelpUIController.AskFromAHelp`).
- Staff: **Convert to MH** opens a ticket from the player's last ahelp line, tells both sides (a staff notice
  stored with the ahelp ticket) and resolves the ahelp ticket; only staff who may answer that ahelp can. When it can't
  (the player left, wrote nothing since the last resolve, or is locked out of Mentor Help), a staff-only line in that
  player's ahelp says why. **MH Queue** opens the queue. Mentors get `(Mentor)` and players with an open question `?` before
  their name. On the ticket panel these sit among the ticket buttons, the marks in the ticket rows (spelled out on
  hover and in the player card; `AHelpTicketsControl.MentorHelp.cs`); with `wg.ahelp.tickets_panel` off, in the
  older panel and its player list (`BwoinkControl.MentorHelp.cs`).
- Mentors: **Send to Staff** closes a ticket and puts it in the player's ahelp as a Gameplay issue, tagged
  `(MENTOR #n)`, with the conversation. The asker's **Report This Mentor** does the same as a Player issue. Each goes
  into the player's open ahelp ticket, keeping its category and claim, or opens one that waits for staff; it is
  stored and copied to the ticket's Discord thread like any line, and the player gets a line saying staff will answer
  there (`BwoinkSystem.RelayMentorTicket`, `AHelpTicketSystem.WGMentorHelpLine`). The fallback's question joins or
  opens a ticket the same way. After any of the three the asker's ahelp window opens, and a staff member who pressed
  Send to Staff gets the ticket panel open on the player's ticket (`WGMentorHelpOpenAHelpEvent`,
  `WGMentorHelpAHelpOpenSystem` on the client).

Ticket lines are copied to the mentors' Discord channel through `wg.mentor.discord_webhook`
(`WGMentorHelpDiscordSystem`), what people wrote as inline code (no markdown, links or invites), at most 50 waiting;
spoiler-safe tickets and take-over notes stay out.

`WGMentorHelpRetentionSystem` runs at startup and at each round's end: it closes rows a stopped server left open
(this server's from before it started, and any server's open a day) and clears transcripts closed more than
`wg.mentor.transcript_days` (180) ago. Each ticket row records its server.

Guidebook: "Getting Help" (`WGMentorHelpGuide`, under the main guide list) explains Mentor Help and when to use the
Admin Help instead; the Mentor Code of Conduct (Mentors module) sits under it.

## Data

- `wolfgate_mentor_ticket`: one row per ticket, with the character name mentors saw, topic, flags, who held the claim
  (credited with the resolve), how it closed (`resolved`, `player`, `idle`, `round_end`, `escalated`, `fallback`)
  and the rating (1, -1 or none).
- `wolfgate_mentor_ticket_message`: each line, with its sender and role (`player`, `mentor`, `staff`, `system`, or
  `note` for a take-over note only responders saw).
  After `wg.mentor.transcript_days` the text and the rating comment are cleared; the rows stay for the numbers.
- `wolfgate_mentor_canned`: canned answers, each with an optional guidebook entry.

Read and written through `ServerDbManager.MentorHelp.cs`.

The menu bar button shows Font Awesome's `user-graduate` glyph from the FontAwesome module (`WGMenuButtonGlyph`),
tinted with the other buttons.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/MentorHelp/AHelpTicketSystem.MentorHelp.cs`](AHelpTicketSystem.MentorHelp.cs)
- [`Content.Server/_WG/MentorHelp/BwoinkSystem.MentorHelp.cs`](BwoinkSystem.MentorHelp.cs)
- [`Content.Server/_WG/MentorHelp/Commands/MentorHelpCommand.cs`](Commands/MentorHelpCommand.cs)
- [`Content.Server/_WG/MentorHelp/MentorTicket.cs`](MentorTicket.cs)
- [`Content.Server/_WG/MentorHelp/ServerDbBase.MentorHelp.cs`](ServerDbBase.MentorHelp.cs)
- [`Content.Server/_WG/MentorHelp/ServerDbManager.MentorHelp.cs`](ServerDbManager.MentorHelp.cs)
- [`Content.Server/_WG/MentorHelp/WGMentorHelpCannedSystem.cs`](WGMentorHelpCannedSystem.cs)
- [`Content.Server/_WG/MentorHelp/WGMentorHelpDiscordSystem.cs`](WGMentorHelpDiscordSystem.cs)
- [`Content.Server/_WG/MentorHelp/WGMentorHelpHistorySystem.cs`](WGMentorHelpHistorySystem.cs)
- [`Content.Server/_WG/MentorHelp/WGMentorHelpRetentionSystem.cs`](WGMentorHelpRetentionSystem.cs)
- [`Content.Server/_WG/MentorHelp/WGMentorHelpSystem.cs`](WGMentorHelpSystem.cs)
- [`Content.Server/_WG/MentorHelp/WGMentorHelpSystem.History.cs`](WGMentorHelpSystem.History.cs)

### Shared

- [`Content.Shared/_WG/MentorHelp/MentorHelpCVars.cs`](../../../Content.Shared/_WG/MentorHelp/MentorHelpCVars.cs)
- [`Content.Shared/_WG/MentorHelp/MentorHelpEvents.cs`](../../../Content.Shared/_WG/MentorHelp/MentorHelpEvents.cs)
- [`Content.Shared/_WG/MentorHelp/MentorHelpHistoryEvents.cs`](../../../Content.Shared/_WG/MentorHelp/MentorHelpHistoryEvents.cs)
- [`Content.Shared/_WG/MentorHelp/WGMentorHelpKeys.cs`](../../../Content.Shared/_WG/MentorHelp/WGMentorHelpKeys.cs)

### Client

- [`Content.Client/_WG/MentorHelp/AHelpTicketsControl.MentorHelp.cs`](../../../Content.Client/_WG/MentorHelp/AHelpTicketsControl.MentorHelp.cs)
- [`Content.Client/_WG/MentorHelp/AHelpUIController.MentorHelp.cs`](../../../Content.Client/_WG/MentorHelp/AHelpUIController.MentorHelp.cs)
- [`Content.Client/_WG/MentorHelp/BwoinkControl.MentorHelp.cs`](../../../Content.Client/_WG/MentorHelp/BwoinkControl.MentorHelp.cs)
- [`Content.Client/_WG/MentorHelp/MentorChatView.cs`](../../../Content.Client/_WG/MentorHelp/MentorChatView.cs)
- [`Content.Client/_WG/MentorHelp/MentorColumns.cs`](../../../Content.Client/_WG/MentorHelp/MentorColumns.cs)
- [`Content.Client/_WG/MentorHelp/MentorGuideLinks.cs`](../../../Content.Client/_WG/MentorHelp/MentorGuideLinks.cs)
- [`Content.Client/_WG/MentorHelp/MentorHelpAHelpHeader.cs`](../../../Content.Client/_WG/MentorHelp/MentorHelpAHelpHeader.cs)
- [`Content.Client/_WG/MentorHelp/MentorHelpLinkTag.cs`](../../../Content.Client/_WG/MentorHelp/MentorHelpLinkTag.cs)
- [`Content.Client/_WG/MentorHelp/MentorHelpUIController.Chat.cs`](../../../Content.Client/_WG/MentorHelp/MentorHelpUIController.Chat.cs)
- [`Content.Client/_WG/MentorHelp/MentorHelpUIController.cs`](../../../Content.Client/_WG/MentorHelp/MentorHelpUIController.cs)
- [`Content.Client/_WG/MentorHelp/MentorHelpWindow.cs`](../../../Content.Client/_WG/MentorHelp/MentorHelpWindow.cs)
- [`Content.Client/_WG/MentorHelp/MentorHelpWindow.Earlier.cs`](../../../Content.Client/_WG/MentorHelp/MentorHelpWindow.Earlier.cs)
- [`Content.Client/_WG/MentorHelp/MentorHistoryControl.cs`](../../../Content.Client/_WG/MentorHelp/MentorHistoryControl.cs)
- [`Content.Client/_WG/MentorHelp/WGClientMentorHelpHistorySystem.cs`](../../../Content.Client/_WG/MentorHelp/WGClientMentorHelpHistorySystem.cs)
- [`Content.Client/_WG/MentorHelp/WGClientMentorHelpSystem.cs`](../../../Content.Client/_WG/MentorHelp/WGClientMentorHelpSystem.cs)
- [`Content.Client/_WG/MentorHelp/WGMentorHelpAHelpOpenSystem.cs`](../../../Content.Client/_WG/MentorHelp/WGMentorHelpAHelpOpenSystem.cs)
- [`Content.Client/_WG/MentorHelp/WGMenuButtonGlyph.cs`](../../../Content.Client/_WG/MentorHelp/WGMenuButtonGlyph.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorAHelpHandoffTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorAHelpHandoffTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorGuideSuggestTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorGuideSuggestTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpClaimTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpClaimTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpCloseStatusTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpCloseStatusTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpDbTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpDbTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpExtrasTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpExtrasTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpHeaderTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpHeaderTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpHistorySearchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpHistorySearchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpHistoryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpHistoryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpNumbersTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpNumbersTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpReopenRulesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpReopenRulesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpRequestTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpRequestTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpRoutingTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpRoutingTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpSoundTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpSoundTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpStaffControlTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpStaffControlTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpTicketTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpTicketTest.cs)
- [`Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpWindowWorkflowTest.cs`](../../../Content.IntegrationTests/Tests/_WG/MentorHelp/MentorHelpWindowWorkflowTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/MentorHelp/guidebook.yml`](../../../Resources/Prototypes/_WG/MentorHelp/guidebook.yml)

### Localization

- [`Resources/Locale/en-US/_WG/MentorHelp/mentor-help.ftl`](../../../Resources/Locale/en-US/_WG/MentorHelp/mentor-help.ftl)

### Guidebook

- [`Resources/ServerInfo/_WG/MentorHelp/Guidebook/GettingHelp.md`](../../../Resources/ServerInfo/_WG/MentorHelp/Guidebook/GettingHelp.md)

## Non-modular edits

- [`Content.Client/Administration/UI/Bwoink/BwoinkControl.xaml`](../../../Content.Client/Administration/UI/Bwoink/BwoinkControl.xaml): Mentor Help on a row of its own, so it doesn't squeeze the player list
- [`Content.Client/Administration/UI/Bwoink/BwoinkControl.xaml.cs`](../../../Content.Client/Administration/UI/Bwoink/BwoinkControl.xaml.cs)
  - mentor badge and open question mark
  - Mentor Help buttons and markers
- [`Content.Client/Input/ContentContexts.cs`](../../../Content.Client/Input/ContentContexts.cs): Mentor Help key
- [`Content.Client/Lobby/UI/LobbyGui.xaml`](../../../Content.Client/Lobby/UI/LobbyGui.xaml): Mentor Help entry in the lobby menu, above the ahelp
- [`Content.Client/Lobby/UI/LobbyGui.xaml.cs`](../../../Content.Client/Lobby/UI/LobbyGui.xaml.cs)
- [`Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs`](../../../Content.Client/Options/UI/Tabs/KeyRebindTab.xaml.cs): Mentor Help key
- [`Content.Client/UserInterface/Systems/Bwoink/AHelpUIController.cs`](../../../Content.Client/UserInterface/Systems/Bwoink/AHelpUIController.cs)
  - a how-to question goes to Mentor Help instead
  - the how-to entry
  - mentors on duty and Ask a Mentor
- [`Content.Client/UserInterface/Systems/MenuBar/GameTopMenuBarUIController.cs`](../../../Content.Client/UserInterface/Systems/MenuBar/GameTopMenuBarUIController.cs): Mentor Help button
- [`Content.Client/UserInterface/Systems/MenuBar/Widgets/GameTopMenuBar.xaml`](../../../Content.Client/UserInterface/Systems/MenuBar/Widgets/GameTopMenuBar.xaml): Mentor Help button beside ahelp
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - Mentor Help tickets, their messages and the canned answers
  - messages gone with their ticket, tickets searched by player, mentor and date
- [`Content.Shared.Database/LogType.cs`](../../../Content.Shared.Database/LogType.cs): Mentor Help ticket messages and state
- [`Resources/keybinds.yml`](../../../Resources/keybinds.yml): Mentor Help on Shift+F1, beside the ahelp
- [`Resources/Prototypes/Guidebook/newplayer.yml`](../../../Resources/Prototypes/Guidebook/newplayer.yml): getting help, Mentor Help and the Mentor Code of Conduct
- [`Resources/ServerInfo/_Mono/Guidebook/Rules/Six_Ahelp.md`](../../../Resources/ServerInfo/_Mono/Guidebook/Rules/Six_Ahelp.md): Rule 6 points to Mentor Help

<!-- WOLFGATE-GENERATED END -->
