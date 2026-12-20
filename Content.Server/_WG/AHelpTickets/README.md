# AHelpTickets

Ahelps as numbered tickets. A player's first message opens a ticket; the first staff reply (in game or from Discord)
claims it; Resolve, Reject or IC issue close it, and a message after that opens a new one. Round end closes whatever
is still open. Every ticket and its lines are stored for good (`wolfgate_ahelp_ticket`, `wolfgate_ahelp_message`),
apart from the panel notices listed below, and each ticket has its own Discord forum thread, renamed and archived when
it closes. A line too long for one Discord message is cut to fit and ends in an ellipsis (`WGFitDiscord`).

Staff get the ticket panel instead of the per-player list (`wg.ahelp.tickets_panel`, on by default):

- Tickets are grouped Unclaimed, Mine, Claimed by others, Closed this round. A row only moves when its own ticket
  changes. Filters: mine, online, has notes, show closed. The search box matches names and #numbers at once; Enter
  searches everything ever said in stored tickets.
- The chat is in the middle as message bubbles: the player on the left, staff on the right (the staffer's own lines
  brighter, admin-only lines amber), notices in the middle. The column on its right has the ticket (number, state and
  player on one line each, cut short with the whole text on hover): Claim, Unclaim, Resolve, Reject, IC issue and
  Reopen (hover text says what the player is shown), Assistance and Export .txt. Under Player are the card (playtime,
  notes, bans, bank, past tickets) and what to look up: Player panel, Notes, Bans, Logs, Investigate, Ticket history.
  Under Quick actions is what to do: Follow, Bring here, Respawn, Unstick, Provide loadout, Kick, Ban. Then the
  player's ships, each opening in Shipmaster, with Jump to go aboard (WGShipAdminSystem.JumpTo). The card keeps
  playtime and antag mark after the player disconnects (the card's stored playtime, and what the admin list said while
  they were on). Case file shows the case file column beside it (CaseFiles). Below the chat are a warning when another
  staffer is typing in the same ahelp, Guidebook and the macro menu.
- Guidebook picks a guidebook page and posts it in the ticket as a link that opens it ([wgguide="ID"/], written by
  the server only for an ID it knows), for the player and staff alike.
- Setting picks a setting from the Options window and posts it the same way ([wgsetting="KEY"/]); the link opens
  Options on its tab with the search narrowed to it. The key is the setting's control names from the window down
  (`WolfgateTabs.ChatTab.FlashAHelpCheckBox`, listed by `OptionsUIController.WgSettings`); the server only checks its
  shape. Keybinds and unnamed controls can't be linked.
- Request assistance pings the other staff who see the ticket: a sound of its own (`wg.ahelp.assist_sound`, the desk
  bell), sent apart from chat so it plays even with admin chat hidden, and an admin chat line with an Open ticket link
  (`[ahelpticket=KEY/]`). It is noted in the ticket's chat for staff, once per ticket every 30 s; with nobody else
  online, the staffer is told so and nothing is noted.
- A ticket number such as `#12` typed in admin chat (in game or from Discord) reaches staff as a link
  (`[wgticketnum=12/]`, added by `AHelpTicketNumberLinks` after the line is escaped, so typed markup stays text). It
  opens this round's ticket in the panel, turning on Show closed for a closed one, or an earlier round's ticket in
  Ticket history; a number with no ticket shows a short popup and opens nothing.
- Provide loadout (Admin flag; on the ticket panel and the Player Panel) hands the player the loadout they picked for
  their job again, into their bag or hands, for free or charged to their bank (all or nothing). The price is fetched
  when the popup opens, and a charge is refused if the price changed since. Staff get a line in the ticket's chat,
  the player a chat message, and it is admin logged.
- The panel's own notices (assistance requests, loadout and ID/PDA results, unstick results, guidebook and setting
  links) are live only: they show in the panel and replay after a reconnect this round, but aren't stored with the
  ticket. Other
  lines are, including system lines such as connects and bans while a ticket is open. The admin log keeps the loadout,
  ID/PDA and unstick record.
- Picking a macro stages it with what it will do; Send fires it. Admin only resets on each ticket change. Bring here,
  Respawn, Unstick and Kick take two clicks; actions that need the player online or in a body grey out without one.
- A line sent while a closed ticket is shown opens a new ticket, and the panel moves to it.
- The panel asks for the round's lines when it is built (`AHelpTicketHistoryRequest`), on top of the push on connect
  and readmin, which can reach the client before it knows it is staff and land in a player window that is then
  replaced. Lines that come twice show once.
- An admin-only note on a player with no ticket this round opens none.
- Who has a ticket open is tracked per staffer (`AHelpTicketViewMessage`) and shown as "Viewing" in the chat's
  bar between the chat and the reply box (with who is typing on its right) and in the list. A staffer with no mouse or typing in the panel for 5 minutes stops counting.
- Seen marks: under the last line on the reader's side, "Seen" or "Not seen yet". Staff see whether the player has had
  the last staff reply on screen (`AHelpTicketSeenMessage`); the player sees whether a staffer has had the ticket open
  since their last line.
- Provide ID/PDA (Admin flag; on the ticket panel and the Player Panel, two clicks) finds the player's own ID wherever
  it is, puts it back in its PDA (or an empty one of theirs, or a new one) and in their hands; with the card gone it
  prints a new pair (`WGIdReissueSystem.Provide`).
- Unstick (Admin flag) runs the player's own Unstick me (`WGUnstuckSystem.TryUnstuck`) without its cooldown; the
  player gets its popup and the ticket a staff line.
- Macros are canned replies that can also change the ticket or run a command. Hosts and Owners own the list:
  `Resources/Prototypes/_WG/AHelpTickets/macros.yml` and `Resources/Locale/en-US/_WG/AHelpTickets/macros.ftl`.
- Unclaimed tickets past `wg.ahelp.stale_minutes` (5) turn orange and bwoink staff again.
- Investigate opens the log investigator on the ticket (LogInvestigator).

Players get the ticket window (`WGPlayerAHelpUIHandler`): with nothing open it is a form (kind of issue, what happened,
Submit); once filed, or once staff write first, it is the conversation as bubbles with the ticket's number and state
on top, Export .txt, Close ticket while one is open, and New ticket once it is closed. A ticket the player closes is
marked Closed by the player (`ClosedByPlayer`), and staff are told it was them. The window is centred only the first
time it opens.

Entry points: `AHelpTicketSystem` (server; fed by `BwoinkSystem.WGTicketLine`), `AHelpTicketClientSystem` and
`WGTicketAHelpUIHandler` (client), the messages in `AHelpTicketMessages.cs`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/AHelpTickets/AHelpTicketNumberLinks.cs`](AHelpTicketNumberLinks.cs)
- [`Content.Server/_WG/AHelpTickets/AHelpTicketSystem.cs`](AHelpTicketSystem.cs)
- [`Content.Server/_WG/AHelpTickets/AHelpTicketSystem.Staff.cs`](AHelpTicketSystem.Staff.cs)
- [`Content.Server/_WG/AHelpTickets/BwoinkSystem.AHelpTickets.cs`](BwoinkSystem.AHelpTickets.cs)
- [`Content.Server/_WG/AHelpTickets/DiscordChatLink.AHelpTickets.cs`](DiscordChatLink.AHelpTickets.cs)
- [`Content.Server/_WG/AHelpTickets/DiscordLink.AHelpTickets.cs`](DiscordLink.AHelpTickets.cs)
- [`Content.Server/_WG/AHelpTickets/ServerDbBase.AHelpTickets.cs`](ServerDbBase.AHelpTickets.cs)
- [`Content.Server/_WG/AHelpTickets/ServerDbManager.AHelpTickets.cs`](ServerDbManager.AHelpTickets.cs)

### Shared

- [`Content.Shared/_WG/AHelpTickets/AHelpTicketCVars.cs`](../../../Content.Shared/_WG/AHelpTickets/AHelpTicketCVars.cs)
- [`Content.Shared/_WG/AHelpTickets/AHelpTicketMessages.cs`](../../../Content.Shared/_WG/AHelpTickets/AHelpTicketMessages.cs)
- [`Content.Shared/_WG/AHelpTickets/WGAHelpMacroPrototype.cs`](../../../Content.Shared/_WG/AHelpTickets/WGAHelpMacroPrototype.cs)

### Client

- [`Content.Client/_WG/AHelpTickets/AHelpTicketClientSystem.cs`](../../../Content.Client/_WG/AHelpTickets/AHelpTicketClientSystem.cs)
- [`Content.Client/_WG/AHelpTickets/AHelpTicketHistoryWindow.cs`](../../../Content.Client/_WG/AHelpTickets/AHelpTicketHistoryWindow.cs)
- [`Content.Client/_WG/AHelpTickets/AHelpTicketLinkTag.cs`](../../../Content.Client/_WG/AHelpTickets/AHelpTicketLinkTag.cs)
- [`Content.Client/_WG/AHelpTickets/AHelpTicketsControl.xaml`](../../../Content.Client/_WG/AHelpTickets/AHelpTicketsControl.xaml)
- [`Content.Client/_WG/AHelpTickets/AHelpTicketsControl.xaml.cs`](../../../Content.Client/_WG/AHelpTickets/AHelpTicketsControl.xaml.cs)
- [`Content.Client/_WG/AHelpTickets/AHelpTicketStatusLabel.cs`](../../../Content.Client/_WG/AHelpTickets/AHelpTicketStatusLabel.cs)
- [`Content.Client/_WG/AHelpTickets/PlayerPanel.AHelpTickets.cs`](../../../Content.Client/_WG/AHelpTickets/PlayerPanel.AHelpTickets.cs)
- [`Content.Client/_WG/AHelpTickets/WGAHelpChatPanel.cs`](../../../Content.Client/_WG/AHelpTickets/WGAHelpChatPanel.cs)
- [`Content.Client/_WG/AHelpTickets/WGChatBubbleRow.cs`](../../../Content.Client/_WG/AHelpTickets/WGChatBubbleRow.cs)
- [`Content.Client/_WG/AHelpTickets/WGGuideLinkTag.cs`](../../../Content.Client/_WG/AHelpTickets/WGGuideLinkTag.cs)
- [`Content.Client/_WG/AHelpTickets/WGGuidePickerWindow.cs`](../../../Content.Client/_WG/AHelpTickets/WGGuidePickerWindow.cs)
- [`Content.Client/_WG/AHelpTickets/WGLoadoutGrantWindow.cs`](../../../Content.Client/_WG/AHelpTickets/WGLoadoutGrantWindow.cs)
- [`Content.Client/_WG/AHelpTickets/WGPlayerAHelpUIHandler.cs`](../../../Content.Client/_WG/AHelpTickets/WGPlayerAHelpUIHandler.cs)
- [`Content.Client/_WG/AHelpTickets/WGSettingLinkTag.cs`](../../../Content.Client/_WG/AHelpTickets/WGSettingLinkTag.cs)
- [`Content.Client/_WG/AHelpTickets/WGSettingPickerWindow.cs`](../../../Content.Client/_WG/AHelpTickets/WGSettingPickerWindow.cs)
- [`Content.Client/_WG/AHelpTickets/WGTicketAHelpUIHandler.cs`](../../../Content.Client/_WG/AHelpTickets/WGTicketAHelpUIHandler.cs)
- [`Content.Client/_WG/AHelpTickets/WGTicketNumberLinkTag.cs`](../../../Content.Client/_WG/AHelpTickets/WGTicketNumberLinkTag.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/AHelpTickets/AHelpTicketHistoryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AHelpTickets/AHelpTicketHistoryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/AHelpTickets/AHelpTicketNumberLinkTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AHelpTickets/AHelpTicketNumberLinkTest.cs)
- [`Content.IntegrationTests/Tests/_WG/AHelpTickets/AHelpTicketPanelTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AHelpTickets/AHelpTicketPanelTest.cs)
- [`Content.IntegrationTests/Tests/_WG/AHelpTickets/AHelpTicketTest.cs`](../../../Content.IntegrationTests/Tests/_WG/AHelpTickets/AHelpTicketTest.cs)

### Unit tests

- [`Content.Tests/_WG/AHelpTickets/DiscordFitTest.cs`](../../../Content.Tests/_WG/AHelpTickets/DiscordFitTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/AHelpTickets/macros.yml`](../../../Resources/Prototypes/_WG/AHelpTickets/macros.yml)

### Localization

- [`Resources/Locale/en-US/_WG/AHelpTickets/ahelp-tickets.ftl`](../../../Resources/Locale/en-US/_WG/AHelpTickets/ahelp-tickets.ftl)
- [`Resources/Locale/en-US/_WG/AHelpTickets/macros.ftl`](../../../Resources/Locale/en-US/_WG/AHelpTickets/macros.ftl)

## Non-modular edits

- [`Content.Client/Administration/UI/Bwoink/BwoinkControl.xaml.cs`](../../../Content.Client/Administration/UI/Bwoink/BwoinkControl.xaml.cs)
  - read once for the sort
  - the sort reads panels without making one for every player
  - the threshold is read once, not twice per comparison
  - ties break on name and id, so the order is the same on every sort
  - follow the player's current body, not the one when they were selected
  - sort helpers, and the subscriptions go with the control
- [`Content.Client/Administration/UI/Bwoink/BwoinkPanel.xaml.cs`](../../../Content.Client/Administration/UI/Bwoink/BwoinkPanel.xaml.cs)
  - connect, resolve and other system lines don't count as new activity
  - bad markup from a relayed name shows as text instead of throwing
- [`Content.Client/Administration/UI/CustomControls/PlayerListControl.xaml.cs`](../../../Content.Client/Administration/UI/CustomControls/PlayerListControl.xaml.cs)
  - keep the selection on the refreshed record, so its body and name are current
  - a closed or popped-out list stops listening, or it kept sorting forever
- [`Content.Client/Administration/UI/PlayerPanel/PlayerPanel.xaml`](../../../Content.Client/Administration/UI/PlayerPanel/PlayerPanel.xaml): Margin and SeparationOverride on this BoxContainer keep the text off the window edge
- [`Content.Client/Administration/UI/PlayerPanel/PlayerPanel.xaml.cs`](../../../Content.Client/Administration/UI/PlayerPanel/PlayerPanel.xaml.cs): Provide loadout, as on the ticket panel
- [`Content.Client/UserInterface/Systems/Bwoink/AHelpUIController.cs`](../../../Content.Client/UserInterface/Systems/Bwoink/AHelpUIController.cs)
  - systems are rebuilt on reconnect, so a window built on the old ones goes with them
  - staff get the ticket panel and players the ticket window unless wg.ahelp.tickets_panel is off
  - the ticket panel pops out on its own
  - a popped-out panel has no Window, so its OS window and control go here
  - the player's ticket number and state
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - ahelp tickets and their messages, kept for good
  - tickets are listed by player and round; messages go with their ticket
  - an ahelp ticket and its transcript, kept for good
- [`Content.Server/Administration/Systems/BwoinkSystem.cs`](../../Administration/Systems/BwoinkSystem.cs)
  - a connect notice, not activity
  - awaited on the main thread; Task.Run read minds, the round id and the database off it
  - every line goes to its ticket
  - a notice, not activity
- [`Content.Server/Chat/Managers/ChatManager.cs`](../../Chat/Managers/ChatManager.cs)
  - a #12 from Discord admin chat links too
  - a typed #12 opens ticket 12 for staff
- [`Content.Server/Discord/DiscordLink/DiscordChatLink.cs`](../../Discord/DiscordLink/DiscordChatLink.cs)
  - a second message waits for the thread the first is creating, instead of making another
  - names go into markup, so a bracket in one can't break the line in game
- [`Content.Shared/Administration/SharedBwoinkSystem.cs`](../../../Content.Shared/Administration/SharedBwoinkSystem.cs): system notices (connects, closes, reminders), told apart from Discord replies that share SystemUserId

<!-- WOLFGATE-GENERATED END -->
