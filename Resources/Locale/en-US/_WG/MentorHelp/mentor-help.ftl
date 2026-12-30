wg-mhelp-sender-mentor = Mentor
wg-mhelp-sender-mentor-numbered = Mentor { $number }
wg-mhelp-sender-staff-numbered = Staff { $number }
wg-mhelp-sender-you = You

wg-mhelp-cooldown = Please wait { $seconds } seconds before asking again.
wg-mhelp-one-open = You already have a question open. Add to it instead.
wg-mhelp-too-long = That's too long. Keep it under { $max } characters.
wg-mhelp-muted = You're locked out of the Mentor Help system right now. You can still use the Admin Help.
wg-mhelp-fallback = No Mentor picked this up in time, so it has gone to Staff as a gameplay question.
wg-mhelp-idle-closed = No one answered in time, so your question was closed. You can ask again at any time.
wg-mhelp-idle-closed-answered = Closed after a while with no new messages.
wg-mhelp-round-closed = The round ended, so your question was closed. Ask again next round if you still need help.
wg-mhelp-escalated-player = Your Mentor passed this question to Staff. You'll hear from them in the Admin Help.

cmd-mhelp-desc = Ask the Mentors a question.
cmd-mhelp-help = Usage: mhelp <question>

wg-mhelp-button = Mentor Help
wg-mhelp-button-tooltip = Mentor Help
wg-mhelp-window-title = Mentor Help
wg-mhelp-intro = Mentors are experienced players who volunteer to answer questions about how the game works.
wg-mhelp-intro-rules = For rule problems or reports about other players, use the Admin Help instead.
wg-mhelp-on-duty = { $count ->
    [one] 1 Mentor on duty
   *[other] { $count } Mentors on duty
    }
wg-mhelp-none-on-duty = No Mentors are on duty right now. Your question is still waiting. If you're impatient, you can try the Admin Help or the Discord.
wg-mhelp-ask-staff = Ask Staff Instead
wg-mhelp-topic-label = Topic
wg-mhelp-topic-ships = Ships
wg-mhelp-topic-combat = Combat
wg-mhelp-topic-medical = Medical
wg-mhelp-topic-trade = Trade, Money, and Economy
wg-mhelp-topic-crafting = Crafting, Building, and Construction
wg-mhelp-topic-interface = Controls and Interface
wg-mhelp-topic-other = Something Else
wg-mhelp-question-placeholder = What would you like to know?
wg-mhelp-secret-box = This Is About a Secret, Active Antagonist, or Event Role
wg-mhelp-secret-hint = Only Mentors who aren't playing this round will see it.
wg-mhelp-send = Ask
wg-mhelp-waiting = Waiting for a Mentor…
wg-mhelp-claimed = A Mentor is looking at your question.
wg-mhelp-reply-placeholder = Reply…
wg-mhelp-end = I'm Done
wg-mhelp-resolved = A Mentor marked this answered. Did it help?
wg-mhelp-rate-up = Yes, It Helped
wg-mhelp-rate-down = Not Really
wg-mhelp-rate-comment = Anything to add? Only Staff see this.
wg-mhelp-reopen = Reopen
wg-mhelp-reopen-hint = You can reopen this for { $minutes } minutes.
wg-mhelp-queue-title = Open Questions
wg-mhelp-queue-empty = No open questions.
wg-mhelp-asker = { $character }
wg-mhelp-asker-lobby = { $character } (not in the round)
wg-mhelp-tag-newbie = New Player
wg-mhelp-tag-secret = Secret Role
wg-mhelp-tag-crew = Your Crew
wg-mhelp-tag-crew-hint = Your character is in their crew. Consider letting a different Mentor answer this.
wg-mhelp-waited = { $minutes } min
wg-mhelp-claim = Claim
wg-mhelp-unclaim = Unclaim
wg-mhelp-take-over = Take Over
wg-mhelp-take-over-note = Why you're taking it over
wg-mhelp-transfer = Hand Over
wg-mhelp-resolve = Mark Answered
wg-mhelp-mode-staff = Mentor Help (Staff View)

wg-bwoink-category-option-howto = How Do I…? (Mentor Help)
wg-mhelp-ahelp-moved = Questions about how to play go to Mentor Help. Your text has been moved there.
wg-mhelp-ahelp-ask = Ask a Mentor
wg-mhelp-ahelp-send = Convert to MH
wg-mhelp-ahelp-sent = { $admin } sent this to Mentor Help.
wg-mhelp-ahelp-badge = Mentor
wg-mhelp-ahelp-open-ticket = Has an open Mentor question
wg-mhelp-ahelp-escalated = Mentor ticket #{ $ticket }, sent to Staff by { $mentor }.
wg-mhelp-ahelp-staff-view = MH Queue
wg-mhelp-escalate = Send to Staff
wg-mhelp-report = Report This Mentor
wg-mhelp-report-sent = Sent to Staff. They'll reply in the Admin Help.
wg-mhelp-from-ahelp = Staff moved your question to Mentor Help, where a Mentor will answer it.
wg-mhelp-discord-opened = Ticket #{ $ticket } opened by { $character } ({ $topic })
wg-mhelp-discord-line = #{ $ticket } { $sender }: { $message }
wg-mhelp-discord-closed = Ticket #{ $ticket } closed: { $reason }

wg-mhelp-guide-suggestions = Guidebook Pages That Might Help
wg-mhelp-guide-link = Link a Guidebook Page
wg-mhelp-canned = Canned Answers
wg-mhelp-canned-insert = Insert
wg-mhelp-canned-edit = Edit
wg-mhelp-sound-option = Play a Sound for New Questions
wg-mhelp-show-staff-option = Show Me as Staff to Askers
wg-mhelp-show-staff-option-tooltip = Players you answer see Staff instead of Mentor beside your replies. Your name stays hidden.

guide-entry-wg-mentor-help = Getting Help

# DRAFT: not on the strings page yet; Moon to confirm or rewrite before the PR.
wg-mhelp-setting-button = Setting
wg-mhelp-setting-link = Link a Setting from Options
wg-mhelp-guide-pick-hint = Pick a page to add its link to your message.
wg-mhelp-setting-pick-hint = Pick a setting to add its link to your message.
wg-mhelp-tag-helpful = Helpful
wg-mhelp-tag-unhelpful = Not Helpful
wg-mhelp-tag-unrated = Not Rated
wg-mhelp-chat-new = Mentor Help #{ $id }: { $sender } asks: { $message }
wg-mhelp-chat-message = Mentor Help #{ $id }: { $sender }: { $message }
wg-mhelp-chat-notice = Mentor Help #{ $id }: { $message }
wg-mhelp-chat-reply = Mentor Help reply: { $message }
wg-mhelp-chat-wrapped = [color={ $color }]{ $text }[/color] [wgmentorhelp={ $id }/]
wg-mhelp-chat-link = [Open Question]
wg-mhelp-chat-link-gone = Question #{ $id } isn't open to you any more.
ui-options-function-wg-open-mentor-help = Open Mentor Help
wg-mhelp-ahelp-reported = Mentor ticket #{ $ticket } reported by the player.
wg-mhelp-ahelp-tag = (MENTOR #{ $ticket })
wg-mhelp-canned-title = Title
wg-mhelp-canned-text = Answer
wg-mhelp-canned-guide = Guidebook page ID (optional)
wg-mhelp-canned-new = New
wg-mhelp-canned-save = Save
wg-mhelp-canned-delete = Delete
wg-mhelp-asker-unknown = Unknown character
wg-mhelp-disabled = Mentor Help is turned off right now.
wg-mhelp-canned-gone = That canned answer was deleted, so your change wasn't saved.
wg-mhelp-ahelp-escalated-player = A Mentor passed your Mentor Help question to Staff. They'll answer you here.
wg-mhelp-ahelp-reported-player = You reported your Mentor Help conversation to Staff. They'll answer you here.
wg-mhelp-ahelp-send-tooltip = Opens a Mentor Help question from the player's last ahelp line, tells them, and resolves their ticket.
wg-mhelp-ahelp-staff-view-tooltip = Opens the Mentor Help queue.
wg-mhelp-ahelp-too-long = Questions about how to play go to Mentor Help, but this one is too long to send. Shorten it to under { $max } characters, then press Ask.
wg-mhelp-ahelp-send-offline = That player isn't connected, so their ahelp can't go to Mentor Help.
wg-mhelp-ahelp-send-nothing = { $player } hasn't written anything in their ahelp since it was last resolved, so there's nothing to send to Mentor Help.
wg-mhelp-ahelp-send-failed = { $player }'s last ahelp message is empty or too long for Mentor Help.
wg-mhelp-ahelp-send-muted = { $player } is locked out of Mentor Help, so their ahelp stays with Staff.
wg-mhelp-ahelp-mark-mentor = ({ wg-mhelp-ahelp-badge })
wg-mhelp-ahelp-mark-question = ?
wg-mhelp-rate-limited = You're doing that too quickly. Wait a few seconds and try again.
wg-mhelp-empty = There's nothing to send.
wg-mhelp-full = This question holds as many messages as it can. End it and ask again, or send it to Staff.
wg-mhelp-asker-secret = Someone (secret role)
wg-mhelp-transcript-asker = { $character } ({ $username }): { $text }
wg-mhelp-transcript-responder = { $sender }: { $text }
wg-mhelp-canned-bad-guide = There's no guidebook page "{ $guide }", so the answer wasn't saved.
wg-mhelp-canned-full = There are already { $max } canned answers. Delete one before adding another.
wg-mhelp-close-reason-resolved = answered
wg-mhelp-close-reason-player = ended by the player
wg-mhelp-close-reason-idle = closed after no messages
wg-mhelp-close-reason-roundend = the round ended
wg-mhelp-close-reason-escalated = sent to Staff
wg-mhelp-close-reason-fallback = no Mentor in time, sent to Staff

# DRAFT: added with the Mentor Help window in the staff panel's layout (PR #800), not on the strings page.
wg-mhelp-reply = Reply
wg-mhelp-closed = This question is closed.
wg-mhelp-settings-tab = Settings
wg-mhelp-off-duty-hint = You're off duty. Go on duty in Settings to see the questions waiting.
wg-mhelp-mine-note = This is your own question, so another Mentor or Staff will answer it. Reply to it on the Mentor Help tab.
wg-mhelp-queue-mine = Your Question
wg-mhelp-tag-closed = Closed
wg-mhelp-tag-yours = Yours
wg-mhelp-tag-claimed = Claimed
wg-mhelp-transfer-refused = Couldn't hand it to { $target }: they can't take it any more.
wg-mhelp-unclaim-staff = Unclaim (Staff)
wg-mhelp-reopened-by-mentor = A Mentor reopened your question.
wg-mhelp-reopen-refused = That question can't be reopened now.
wg-mhelp-canned-none = No canned answers yet.
wg-mhelp-ask-another = Ask Something Else
wg-mhelp-pick-hint = Pick a question on the left to read and answer it.
wg-mhelp-transfer-none = No one else on duty can take this one.
wg-mhelp-reply-reopen-placeholder = Reply to reopen it…
wg-mhelp-queue-search = Search by name or #number
wg-mhelp-queue-filtered = No questions match the search or filters.
wg-mhelp-filter-mine = Mine
wg-mhelp-filter-mine-tooltip = Only the questions you hold.
wg-mhelp-filter-waiting = Waiting
wg-mhelp-filter-waiting-tooltip = Only the questions no one has claimed yet.
wg-mhelp-filter-closed = Closed
wg-mhelp-filter-closed-tooltip = Also show questions closed in the last few minutes.
wg-mhelp-group = { $title } ({ $count })
wg-mhelp-group-waiting = Waiting
wg-mhelp-group-yours = Claimed by You
wg-mhelp-group-claimed = Claimed by Others
wg-mhelp-group-own = Asked by You
wg-mhelp-group-closed = Closed
wg-mhelp-number = #{ $id }
wg-mhelp-header = #{ $id } · { $state }
wg-mhelp-header-claimed = #{ $id } · { $state } by { $mentor }
wg-mhelp-state-waiting = Waiting
wg-mhelp-state-claimed = Claimed
wg-mhelp-state-answered = Answered
wg-mhelp-state-closed = Closed
wg-mhelp-section-question = Question
wg-mhelp-section-hand-over = Hand Over
wg-mhelp-section-take-over = Take Over
wg-mhelp-section-your-question = Your Question
wg-mhelp-section-rate = Did This Help?
wg-mhelp-claim-tooltip = Take this question so other Mentors know you're answering it.
wg-mhelp-unclaim-tooltip = Let go of this question so someone else can answer it.
wg-mhelp-resolve-tooltip = Close it as answered. The player can rate it, and reopen it for a few minutes.
wg-mhelp-reopen-tooltip = Open it again. Only possible for a few minutes after it closed.
wg-mhelp-guide-button = Guidebook
wg-mhelp-canned-insert-tooltip = Put the picked answer in your reply. You can change it before you send.
wg-mhelp-canned-edit-tooltip = Add, change or delete canned answers.
wg-mhelp-none-on-duty-form = No Mentors are on duty right now. You can still ask and wait for one, or try the Admin Help.

# DRAFT: from the PR #800 review fixes, not on the strings page.
wg-mhelp-reply-not-reopened = That question is closed and can't be reopened now. Ask a new one instead.
wg-mhelp-tag-typing = Typing
wg-mhelp-tag-separator = {" · "}
wg-mhelp-asker-with-username = { $asker } ({ $username })

# DRAFT: warnings for the buttons that ask for a second press, not on the strings page.
wg-mhelp-end-warning = Your question closes. You can reopen it for a few minutes after.
wg-mhelp-report-warning = This sends the whole conversation to Staff through the Admin Help.
wg-mhelp-resolve-warning = The question closes as answered. The player can rate it and reopen it for a few minutes.
wg-mhelp-escalate-tooltip = Pass this question to Staff as a gameplay ahelp.
wg-mhelp-escalate-warning = Staff get it as a gameplay ahelp with the whole conversation, and it closes here.
wg-mhelp-canned-delete-warning = The canned answer is deleted and can't be brought back.
wg-mhelp-composer-hint = Enter sends. Shift+Enter starts a new line.

# DRAFT: from the test server fixes, not on the strings page.
wg-mhelp-ask-back = Back to My Last Question

# DRAFT: the History tab, not on the strings page.
wg-mhelp-history-tab = History
wg-mhelp-history-search = Search by #number, name or words in the messages
wg-mhelp-history-search-tooltip = A number finds that ticket. Words in the messages are searched from { $letters } letters on.
wg-mhelp-history-search-button = Search
wg-mhelp-history-load-more = Load More
wg-mhelp-history-searching = Searching…
wg-mhelp-history-empty = No tickets match.
wg-mhelp-history-pick = Pick a ticket on the left to read it.
wg-mhelp-history-title = #{ $id }, opened { $date }
wg-mhelp-history-asker = Asked by { $asker }
wg-mhelp-history-mentor = Mentor: { $mentor }
wg-mhelp-history-nobody = Nobody answered
wg-mhelp-history-open = Still open
wg-mhelp-history-closed = Closed: { $reason }
wg-mhelp-history-helpful = Rated helpful
wg-mhelp-history-unhelpful = Rated not helpful
wg-mhelp-history-unrated = Not rated
wg-mhelp-history-topic = Topic: { $topic }
wg-mhelp-history-cleared = (text deleted after the retention period)

# DRAFT: the asker's earlier questions on the Ask tab, not on the strings page.
wg-mhelp-earlier = Earlier Questions
wg-mhelp-earlier-row = #{ $id } · { $state } · { $topic } · { $time }

# DRAFT: the lasting status of a question that went to Staff on its own, not on the strings page.
wg-mhelp-closed-fallback = No Mentor picked this up in time, so it went to Staff. They'll answer you in the Admin Help.
