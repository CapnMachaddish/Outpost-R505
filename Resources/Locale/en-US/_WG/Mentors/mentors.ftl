wg-mentor-duty-on = You're on duty as a Mentor.
wg-mentor-duty-off = You're off duty. You won't get questions or show Mentor marks.
wg-mentor-duty-toggle = On Duty
wg-mentor-duty-start-off = Start Every Connection Off Duty
wg-mentor-who = { $count ->
    [one] 1 Mentor is on duty.
   *[other] { $count } Mentors are on duty.
    }
wg-mentor-who-names = Mentors on duty:
wg-mentor-granted = You're now a { $tier }. Open Mentor Help (Shift+F1) to see open questions.
wg-mentor-revoked = You've lost your Mentor status. Reason: { $reason }
wg-mentor-tier-changed = Your Mentor tier is now { $tier }.
wg-mentor-restored = Your Mentor status has been restored.
wg-mentor-tier-trainee = Trainee Mentor
wg-mentor-tier-mentor = Mentor
wg-mentor-tier-senior = Senior Mentor

cmd-mentor-desc = Manage Mentors, or your own Mentor duty status.
cmd-mentor-help = Usage: mentor on | off | list | grant <player> [tier] | revoke <player> <reason> | tier <player> <trainee|mentor|senior> | restore <player>
cmd-mentorwho-desc = Show how many Mentors are on duty.
wg-mentor-cmd-not-mentor = You aren't a Mentor.
wg-mentor-cmd-no-player = No player called { $player }.
wg-mentor-cmd-done = { $player } is now a { $tier }.
wg-mentor-cmd-revoked = { $player } is no longer a Mentor.

wg-chat-channel-humanized-mentor = Mentor
wg-chat-select-mentor = Mentor
wg-mentor-chat-wrap = MENTOR: { $name }: { $message }
cmd-msay-desc = Send a message to Mentor chat.
cmd-msay-help = Usage: msay <message>
hud-chatbox-select-channel-Mentor = { wg-chat-select-mentor }
hud-chatbox-channel-MentorChat = { wg-chat-channel-humanized-mentor }

wg-mentor-examine = They are a Mentor.
wg-examine-chip-mentor = Mentor
wg-mentor-card-tooltip = This player is a Mentor. Ask them how the game works in Mentor Help (Shift+F1).
wg-mentor-crown-option = Show My Mentor Crown

guide-entry-wg-mentor-coc = Mentor Code of Conduct

cmd-mentorban-desc = Ban a player from being a Mentor, or from Mentor Help.
cmd-mentorban-help = Usage: mentorban <player> <mentor|help> <minutes or 0 for permanent> <reason>
wg-mentor-banned = You've been banned from being a Mentor until { $until }: { $reason }
wg-mentor-banned-permanent = You've been banned from being a Mentor: { $reason }
wg-mentor-inactive = You haven't played for { $days } days, so your Mentor status is now inactive.
wg-mentor-resigned = You've stopped being a Mentor. Thank you for your help.
wg-mentor-app-queued = Thanks for applying. Staff or a Senior Mentor will look at it soon.
wg-mentor-app-denied = Your Mentor application wasn't approved: { $reason } You can apply again from { $date }.
wg-mentor-page-button = Mentoring
wg-mentor-page-title = Mentoring
wg-mentor-page-intro = Mentors answer other players' questions about how the game works. Once you have enough hours and a clean record, you can apply here.
wg-mentor-page-progress = You've played { $hours } of the { $needed } hours needed to apply.
wg-mentor-page-status = You're a { $tier }.
wg-mentor-page-pending = Your application is waiting for review.
wg-mentor-page-inactive = You've been marked inactive after a long break. Reactivate to take questions again.
wg-mentor-page-reactivate = Reactivate
wg-mentor-page-resign = Stop Being a Mentor
wg-mentor-page-resign-warning = You won't be able to apply again for { $days } days.
wg-mentor-page-read-code = Read the Mentor Code of Conduct
wg-mentor-page-agree = I've Read the Mentor Code of Conduct and Will Follow It
wg-mentor-page-no-hours = You need { $needed } hours to apply.
wg-mentor-page-no-mentor-ban = You're banned from being a Mentor until { $until }.
wg-mentor-page-no-reapply = You can apply again from { $date }.
wg-mentor-page-discord-linked = Discord linked. You'll get the Mentor role there.
wg-mentor-page-discord-unlinked = Link your Discord to get the Mentor role there.
wg-mentor-page-link = Link Discord
wg-mentor-form-intro = A few questions so Staff know what you're good at. Short answers are fine.
wg-mentor-form-q1 = Why do you want to be a Mentor?
wg-mentor-form-q2 = Which parts of the game do you know well?
wg-mentor-form-q3 = A new player asks about something you aren't sure of. What do you do?
wg-mentor-form-q4 = Have you helped new players before, here or in another game?
wg-mentor-form-q5 = Anything else Staff should know?
wg-mentor-tab = Mentors
wg-mentor-tab-roster = Roster
wg-mentor-tab-applications = Applications
wg-mentor-tab-tickets = Tickets
wg-mentor-tab-stats = Stats
wg-mentor-tab-grant = Grant
wg-mentor-tab-revoke = Revoke
wg-mentor-tab-tier = Change Tier
wg-mentor-tab-restore = Restore
wg-mentor-tab-notes = Staff Notes
wg-mentor-tab-history = History
wg-mentor-tab-approve = Approve
wg-mentor-tab-deny = Deny
wg-mentor-tab-reason = Reason the player will see
wg-mentor-tab-search = Search by player, Mentor or ticket number
wg-mentor-board-tab = Leaderboard
wg-mentor-board-week = This Week
wg-mentor-board-month = This Month
wg-mentor-board-all = All Time
wg-mentor-board-empty = No tickets in this period yet.
wg-mentor-board-few-ratings = Too few ratings
wg-mentor-board-col-mentor = Mentor
wg-mentor-board-col-resolved = Resolved
wg-mentor-board-col-helpful = Helpful
wg-mentor-board-col-rating = Rated Helpful
wg-mentor-board-col-first-answer = First Answer
wg-mentor-board-col-assists = Assists
wg-mentor-board-col-watches = Watches
wg-mentor-board-col-critters = Critter Visits
guide-entry-wg-mentor-staff = Managing Mentors


# DRAFT: not on the strings page yet; Moon to confirm or rewrite before the PR.
wg-mentor-chat-icon-tooltip = Mentor on duty
wg-mentor-cmd-not-on-roster = { $player } isn't a Mentor.
wg-mentor-cmd-not-restorable = { $player } isn't suspended or inactive, or still has a ban in force.
wg-mentor-cmd-grant-restore = { $player } is suspended or inactive. Use mentor restore to bring them back.
wg-mentor-cmd-list-empty = Nobody is on the Mentor roster.
wg-mentor-cmd-list-row = { $player }: { $tier }, { $state }
wg-mentor-state-active = active
wg-mentor-state-inactive = inactive
wg-mentor-state-suspended = suspended
wg-mentor-cmd-failed = That didn't go through; the error is in the server log.
wg-mentor-state-revoked = revoked
wg-mentor-state-resigned = resigned
wg-mentor-page-no-mentor-ban-permanent = You're banned from being a Mentor.
wg-mentor-review-gone = That application isn't waiting for review any more.
wg-mentor-review-no-reason = Give a reason; the player will see it.
wg-mentor-review-approved = Approved.
wg-mentor-review-denied = Denied.
wg-mentor-review-none = No applications are waiting.
wg-mentor-tab-transcript-cleared = (text deleted after the retention period)
wg-mentor-tab-done = { $action ->
    [grant] { $player } is now a { $tier }.
    [revoke] { $player } is no longer a Mentor.
    [tier] { $player } is now a { $tier }.
    [restore] { $player } is an active Mentor again.
   *[notes] Saved the staff notes of { $player }.
    }
wg-mentor-tab-not-done = Nothing changed for { $player }: they're already at that tier.
wg-mentor-tab-player = Player name or user id
wg-mentor-tab-search-button = Search
wg-mentor-tab-on-duty = on duty
wg-mentor-tab-online = online
wg-mentor-tab-offline = offline
wg-mentor-tab-row = { $player }: { $tier }, { $state }, { $duty }. { $resolved } resolved, { $helpful } of { $rated } rated helpful. Last seen { $active }.
wg-mentor-tab-ticket-row = #{ $id } { $date } { $character } ({ $player }), { $mentor }, { $reason }
wg-mentor-board-col-escalations = Sent to Staff
wg-mentor-board-fallbacks = Unanswered tickets sent to Staff this period: { $count }
wg-chat-channel-desc-Mentor = Talk with the other Mentors and Staff.
wg-mentor-list-group = { $title } ({ $count })
wg-mentor-roster-search = Search by name
wg-mentor-roster-active = Active
wg-mentor-roster-inactive = Inactive
wg-mentor-roster-suspended = Suspended
wg-mentor-roster-former = Former
wg-mentor-tab-online-filter = Online
wg-mentor-tab-on-duty-filter = On Duty
wg-mentor-roster-filtered = No Mentors match the search or filters.
wg-mentor-roster-row = { $player } · { $tier } · { $duty }
wg-mentor-roster-state = { $tier }, { $state }, { $duty }
wg-mentor-roster-has-notes = Has staff notes.
wg-mentor-roster-none-selected = Pick a Mentor to see their record.
wg-mentor-roster-pick-first = Pick a Mentor from the list first.
wg-mentor-roster-granted = Granted
wg-mentor-roster-last-seen = Last Seen
wg-mentor-roster-helpful-value = { $helpful } of { $rated }
wg-mentor-roster-no-history = No history yet.
wg-mentor-roster-no-notes = No notes yet.
wg-mentor-roster-section-mentor = Mentor
wg-mentor-roster-section-grant = Add a Mentor
wg-mentor-tab-notes-placeholder = Staff notes; only Staff see them
wg-mentor-tab-save-notes = Save Notes
wg-mentor-tab-tier-tooltip = Moves them to the tier picked above.
wg-mentor-tab-tier-same = They're already this tier. Pick another above.
wg-mentor-tab-restore-tooltip = Makes a suspended or inactive Mentor active again.
wg-mentor-tab-restore-unavailable = Only a suspended or inactive Mentor can be restored.
wg-mentor-tab-revoke-tooltip = Takes their Mentor status away. They'll see the reason.
wg-mentor-tab-revoke-no-reason = Write a reason first; they'll see it.
wg-mentor-tab-revoke-former = They aren't a Mentor any more.
wg-mentor-tab-revoke-warning = They lose their Mentor status at once and see your reason. The revocation stays on their record.
wg-mentor-tab-notes-tooltip = Replaces their staff notes with the box above.
wg-mentor-tab-notes-unchanged = Change the notes above first.
wg-mentor-tab-grant-tooltip = Makes this player a Mentor at the tier beside it.
wg-mentor-tab-grant-no-name = Type a player name or user id first.
wg-mentor-tab-tickets-empty = No tickets match.
wg-mentor-tab-transcript-none = Pick a ticket to read it.
wg-mentor-tab-transcript-empty = This ticket has no messages.
wg-mentor-tab-ticket-section = Ticket
wg-mentor-tab-ticket-line = #{ $id } { $time } · { $character } ({ $player }){ $rating ->
    [up] {" "}· helpful
    [down] {" "}· not helpful
   *[none] {""}
    }
wg-mentor-tab-ticket-title = #{ $id }, opened { $date }
wg-mentor-tab-ticket-asker = Asked by { $character } ({ $player })
wg-mentor-tab-ticket-mentor = Answered by { $mentor }
wg-mentor-tab-ticket-unanswered = Nobody answered it.
wg-mentor-tab-ticket-closed = Closed: { $reason }
wg-mentor-tab-ticket-helpful = Rated helpful
wg-mentor-tab-ticket-unhelpful = Rated not helpful
wg-mentor-tab-ticket-unrated = Not rated
wg-mentor-tab-ticket-pick-first = Pick a ticket from the list first.
wg-mentor-tab-ticket-player-tickets = Player's Tickets
wg-mentor-tab-ticket-player-tooltip = Searches for this player's tickets.
wg-mentor-tab-ticket-mentor-tickets = Mentor's Tickets
wg-mentor-tab-ticket-mentor-tooltip = Searches for this Mentor's tickets.
wg-mentor-review-days-default = Days; leave empty for the server's default
wg-mentor-review-no-answer = No answer.
wg-mentor-review-record = Record
wg-mentor-review-record-none = Nothing flagged.
wg-mentor-review-approve-tooltip = Makes them a Trainee Mentor.
wg-mentor-review-deny-tooltip = Turns the application down. They'll see the reason.
wg-mentor-review-deny-warning = They'll see your reason and can't apply again until the wait ends.
wg-mentor-board-col-rank = Rank
wg-mentor-page-section-progress = Progress
wg-mentor-page-section-status = Status
wg-mentor-page-section-requirements = Requirements
wg-mentor-page-section-discord = Discord
wg-mentor-page-section-code = Code of Conduct
wg-mentor-page-section-apply = Apply for Mentor
wg-mentor-page-hours = { $hours } / { $needed } hours
wg-mentor-page-check = ● { $text }
wg-mentor-page-met-hours = You've played the { $needed } hours needed.
wg-mentor-page-met-ban = You have no active ban.
wg-mentor-page-met-record = Your record has been clean for { $days } days.
wg-mentor-page-open-guidebook = Open in the Guidebook
wg-mentor-page-apply-agree-first = Tick the box above first.
wg-mentor-page-resign-tooltip = Leave the Mentor roster.
wg-mentor-page-reactivate-tooltip = Start taking questions again.
wg-mentor-page-reactivate-unavailable = Only an inactive Mentor can reactivate.
wg-mentor-suspended = Your Mentor status is suspended because of a ban. It comes back by itself once the ban is over.
wg-mentor-suspended-until = Your Mentor status is suspended because of a ban until { $until }. It comes back by itself once the ban is over.
wg-mentor-suspended-permanent = Your Mentor status is suspended because of a permanent ban.
wg-mentor-suspended-ended = Your ban is over. Your Mentor status comes back at the next round start or when you reconnect.
wg-mentor-promoted = You've been promoted from Trainee to Mentor. Well done!
wg-mentor-app-auto = You're now a Trainee Mentor. Welcome! Open Mentor Help to see the open questions.
wg-mentor-app-approved = Your Mentor application was approved. Welcome to the Mentors!
wg-mentor-page-eligible = You've played { $hours } hours, enough to apply to be a Mentor. Mentoring in the Esc menu shows whether anything else is needed.
wg-mentor-page-no-ban = You can't apply while you have a ban in force. That includes a job ban and a Mentor Help mute.
wg-mentor-page-no-record = You can apply once your record has been clean for { $days } days: no bans and no serious notes in that time.
wg-mentor-page-loading = Loading…
wg-mentor-page-disabled = Mentors aren't available on this server.
wg-mentor-page-withdraw = Withdraw My Application
wg-mentor-page-withdraw-warning = Staff won't review it. You can send a new one at once.
wg-mentor-page-withdraw-tooltip = Takes your application out of the queue. You can apply again at once.
wg-mentor-page-withdrawn = You've withdrawn your Mentor application.
wg-mentor-page-optional = { $question } (optional)
wg-mentor-page-counter = { $length } / { $max }
wg-mentor-page-apply-blocked = You can't apply yet; the requirements above say why.
wg-mentor-page-apply-answers = Answer every question but the optional one first.
wg-mentor-page-apply-too-long = Keep each answer to { $max } characters.
wg-mentor-page-answers-needed = Answer every question but the last one before you apply.
wg-mentor-page-denial-reason = Why your last application wasn't approved: { $reason }
wg-mentor-review-own = You can't review your own application.
wg-mentor-review-on-roster = They're already on the Mentor roster, so the application was closed.
wg-mentor-review-blocked = They can't be approved now: { $reason }
wg-mentor-review-needs-staff = Only Staff can approve this one: something on the record needs a Staff look.
wg-mentor-review-read-only = You can read this application, but approving or denying it needs the Moderator flag or a Senior Mentor.
wg-mentor-review-needs-staff-note = Something on this player's record needs a Staff look. You can deny it, but only Staff can approve it.
wg-mentor-review-approve-warning = They become a Trainee Mentor at once and are told so.
wg-mentor-review-notes-hidden = This player has admin notes in the clean-record window. Reading them needs the View Notes flag.
wg-mentor-review-days-invalid = Days must be a number from 1 to { $max }, or left empty.
wg-mentor-concern-minor-notes = { $count ->
    [one] A minor note in the clean-record window.
   *[other] { $count } minor notes in the clean-record window.
    }
wg-mentor-concern-secret-notes = { $count ->
    [one] A secret note in the clean-record window. The player doesn't know about it.
   *[other] { $count } secret notes in the clean-record window. The player doesn't know about them.
    }
wg-mentor-concern-pardoned-bans = { $count ->
    [one] A pardoned ban in the clean-record window.
   *[other] { $count } pardoned bans in the clean-record window.
    }
wg-mentor-concern-revoked-before = Their Mentor status was revoked before.
wg-mentor-concern-resigned-suspended = They resigned while suspended.
wg-mentor-cmd-banned = { $player } has a ban in force, so they can't be made a Mentor until it's over.
wg-mentor-tab-no-access = You don't have the admin flags for this part of the Mentors tab.
wg-mentor-tab-no-moderator = Changing the roster needs the Moderator flag.
wg-mentor-tab-grant-on-roster = { $player } is already on the roster. Pick them in the list to change their tier.
wg-mentor-roster-history-loading = Loading the history…
wg-mentor-history-server = the server
wg-mentor-history-line = { $time } { $what } ({ $by })
wg-mentor-history-line-why = { $time } { $what } ({ $by }): { $why }
wg-mentor-history-granted-trainee = made a Trainee Mentor
wg-mentor-history-granted-mentor = made a Mentor
wg-mentor-history-granted-senior = made a Senior Mentor
wg-mentor-history-tier-trainee = tier changed to Trainee Mentor
wg-mentor-history-tier-mentor = tier changed to Mentor
wg-mentor-history-tier-senior = tier changed to Senior Mentor
wg-mentor-history-promoted-mentor = promoted to Mentor
wg-mentor-history-revoked = revoked
wg-mentor-history-restored = restored
wg-mentor-history-restored-ban-ended = restored when their ban ended
wg-mentor-history-reactivated = came back from inactive
wg-mentor-history-resigned = resigned
wg-mentor-history-inactive = marked inactive after a long absence
wg-mentor-history-suspended = suspended
wg-mentor-history-suspended-ban = suspended for a ban
wg-mentor-history-suspended-mentor-ban = suspended for a mentor ban
wg-mentor-close-resolved = resolved
wg-mentor-close-player = ended by the asker
wg-mentor-close-idle = closed for no activity
wg-mentor-close-round-end = closed at round end
wg-mentor-close-escalated = sent to Staff
wg-mentor-close-fallback = unanswered, sent to Staff
wg-mentor-tab-ticket-nobody = nobody
wg-mentor-tab-ticket-open = still open
wg-mentor-board-mine = You're ranked { $rank } of { $total }: { $resolved } resolved, { $percent ->
    [none] too few ratings to show a share
   *[other] { $percent }% rated helpful
    }, { $assists } assists.
wg-mentor-board-share = { $percent }%
wg-mentor-ban-panel-group = Mentor
wg-mentor-ban-panel-mentor = Mentor Ban
wg-mentor-ban-panel-help = Mentor Help Mute
wg-mentor-ban-panel-mentor-tooltip = Takes their Mentor status away for the ban's length and stops them applying.
wg-mentor-ban-panel-help-tooltip = Stops them opening or writing in Mentor Help tickets. The admin help still works.
wg-mentor-ban-cmd-existing = { $player } already has a { $role } ban in force, until { $until }.
wg-mentor-ban-cmd-done = Placed a { $role } ban on { $player }, until { $until }.
wg-mentor-ban-cmd-permanent = it's lifted

# DRAFT: the application form window, Staff Testing; Moon to confirm or rewrite before the PR.
wg-mentor-page-open-form = Apply for Mentor
wg-mentor-form-title = Apply for Mentor
wg-mentor-form-submit = Submit
wg-mentor-page-section-staff = Staff Testing
wg-mentor-page-staff-help = For testing the Mentor screens. Join puts you on the roster at the tier picked, skipping the requirements. Leave takes you off with no record and no wait, and closes any application you have waiting.
wg-mentor-page-staff-join = Join
wg-mentor-page-staff-leave = Leave
wg-mentor-page-staff-join-tooltip = Puts you on the roster at the tier picked, or changes your tier. No hours, record, Discord or application needed.
wg-mentor-page-staff-leave-tooltip = Deletes your roster row and closes any application you have waiting, so you can apply again at once.
wg-mentor-page-staff-banned = You can't join the roster while a ban or Mentor ban is in force.
wg-mentor-page-staff-blocked = You're suspended or inactive on the roster, so you can't join at a tier. Press Leave first.
wg-mentor-page-staff-nothing = You aren't on the roster and have no application waiting.
wg-mentor-page-apply-staff = Staff can apply past the requirements for testing. The application is still reviewed under the server's application mode.
wg-mentor-page-staff-leave-first = You're on the roster. Press Leave first to test applying.
wg-mentor-option-show-icons = Show Mentor Icons
wg-mentor-option-show-icons-tooltip = Shows a crown over on-duty Mentors.
wg-mentor-crown-option-tooltip = Players see it only if they turn on Show Mentor Icons in the options.

# DRAFT: the Applications page as cards, and the review window; Moon to confirm or rewrite before the PR.
wg-mentor-review-search = Search by name or #number
wg-mentor-review-needs-staff-label = Needs Staff
wg-mentor-review-has-concerns = Has Concerns
wg-mentor-review-sort-oldest = Oldest First
wg-mentor-review-sort-newest = Newest First
wg-mentor-review-sort-hours = Most Hours
wg-mentor-review-count = { $count ->
    [one] 1 waiting
   *[other] { $count } waiting
    }
wg-mentor-review-filtered = No applications match the search or filters.
wg-mentor-review-number = #{ $id }
wg-mentor-review-concerns = { $count ->
    [one] 1 Concern
   *[other] { $count } Concerns
    }
wg-mentor-review-clean = Clean Record
-wg-mentor-review-waiting = { $days ->
    [0] under a day
    [one] 1 day
   *[other] { $days } days
    }
wg-mentor-review-summary = { $hours ->
    [one] 1 hour
   *[other] { $hours } hours
    } played · applied { $date } · waiting { -wg-mentor-review-waiting(days: $days) }
wg-mentor-review-open = Review
wg-mentor-review-title = Review Application #{ $id }
wg-mentor-review-decision = Decision
wg-mentor-review-days = Days Before They Can Apply Again
wg-mentor-review-reason = Reason the Player Will See
