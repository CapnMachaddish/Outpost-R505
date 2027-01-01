wg-feedback-button = Report a Bug / Suggest
wg-feedback-button-tooltip = Report a bug or suggest something
wg-feedback-window-title = Bug reports and suggestions
wg-feedback-tab-bug = Bug report
wg-feedback-tab-suggestion = Suggestion
wg-feedback-tab-history = My reports

wg-feedback-category = Area
wg-feedback-category-gameplay = Gameplay
wg-feedback-category-ships = Ships
wg-feedback-category-combat = Combat
wg-feedback-category-medical = Medical
wg-feedback-category-interface = Interface
wg-feedback-category-map = Maps
wg-feedback-category-visual = Sprites and visuals
wg-feedback-category-audio = Audio
wg-feedback-category-performance = Performance
wg-feedback-category-other = Other

wg-feedback-severity = How bad
wg-feedback-severity-minor = Minor
wg-feedback-severity-major = Major
wg-feedback-severity-blocking = Can't play

wg-feedback-when = When did it happen?
wg-feedback-when-now = Just Now
wg-feedback-when-minutes = A Few Minutes Ago
wg-feedback-when-earlier = Earlier

wg-feedback-title = Title
wg-feedback-title-placeholder = One line that says what this is about
wg-feedback-description-bug = What happened
wg-feedback-description-bug-placeholder = What went wrong? What were you doing at the time?
wg-feedback-description-suggestion = What you'd like, and why
wg-feedback-description-suggestion-placeholder = What would you change, and why?
wg-feedback-steps = How to make it happen again
wg-feedback-steps-placeholder = 1. ...
wg-feedback-expected = What you expected instead
wg-feedback-expected-placeholder = Leave empty if it's obvious.

wg-feedback-screenshot = Include a screenshot taken when you opened this form
wg-feedback-screenshot-late = Include a screenshot from when you began to write
wg-feedback-attached-note = [color=#999999]A report carries your account, your character, what is around you, and your game's version and settings. It also carries the errors of your game and the server and the admin log's lines about you, { $when ->
    [earlier] from as far back as they go
   *[other] from { $minutes } minutes before you started this report
} until you send it.[/color]
wg-feedback-draft-note = You haven't sent this one yet.
wg-feedback-draft-discard = Discard Draft
wg-feedback-draft-discard-warning = This empties the form, and you can't get the text back.
wg-feedback-submit = Send
wg-feedback-sending = Sending...
wg-feedback-sent = [color=#7fd17f]Sent as #{ $id }. Thank you.[/color]
wg-feedback-error = [color=#e06c6c]{ $error }[/color]

wg-feedback-error-invalid = That report can't be read. Try again.
wg-feedback-error-title-short = Give it a title.
wg-feedback-error-title-long = The title is too long.
wg-feedback-error-description-short = Describe it in a sentence or two.
wg-feedback-error-text-long = That's too long. Cut it down.
wg-feedback-error-disabled = Reports are turned off on this server.
wg-feedback-error-cooldown = Wait { $seconds } { $seconds ->
    [one] second
   *[other] seconds
} before sending another.
wg-feedback-error-daily = You've sent the most reports allowed in a day.
wg-feedback-error-failed = The server couldn't store that. Try again later.

wg-feedback-history-loading = Loading...
wg-feedback-history-empty = You haven't sent anything yet.
wg-feedback-status-pending = Pending
wg-feedback-status-checked = Checked
wg-feedback-status-fixed = Fixed
wg-feedback-status-nonissue = Non-Issue
wg-feedback-status-accepted = Accepted
wg-feedback-status-declined = Declined
wg-feedback-status-read = Read
wg-feedback-status-resolved = Resolved
wg-feedback-status-withdrawn = Withdrawn
wg-feedback-entry-header = [bold]#{ $id }[/bold] [color=#999999]{ $kind }, { $date }[/color] [color={ $color }][bold]{ $status }[/bold][/color]
wg-feedback-entry-title = { $title }
wg-feedback-entry-staff = [color=#8fb7e0]Staff: { $message }[/color]

wg-feedback-withdraw-open = Withdraw...
wg-feedback-withdraw-tooltip = Take this report back, if it is fixed or you no longer want it looked at.
wg-feedback-withdraw-reason = Reason, if you want to give one
wg-feedback-withdraw = Withdraw
wg-feedback-withdraw-warning = Staff still see the report, marked withdrawn. Only they can reopen it.
wg-feedback-withdraw-error-cooldown = Wait a second before you withdraw another report.
wg-feedback-withdraw-error-failed = The server couldn't withdraw that report. Try again later.
wg-feedback-withdraw-error-refresh = The server couldn't load your reports. Open My reports again to see them.

wg-feedback-notice-title = Report update
wg-feedback-notice-intro = Staff have looked at what you sent in.
wg-feedback-notice-ok = OK

wg-feedback-kind-bug = bug report
wg-feedback-kind-suggestion = suggestion
wg-feedback-kind-survey = shift survey
wg-feedback-entry-kind-bug = Bug report
wg-feedback-entry-kind-suggestion = Suggestion
wg-feedback-entry-kind-survey = Shift survey

wg-feedback-survey-chip = [bold]How was your shift?[/bold] Staff read every response.
wg-feedback-survey-chip-leaving = [bold]How was your shift?[/bold]
wg-feedback-survey-chip-give = Give feedback
wg-feedback-survey-chip-later = Not now
wg-feedback-survey-chip-leave = Leave now
wg-feedback-survey-chip-never = Never show again
wg-feedback-survey-title = Shift survey
wg-feedback-survey-enjoy = Did you enjoy your shift?
wg-feedback-survey-enjoy-low = Not at all
wg-feedback-survey-enjoy-high = Loved it
wg-feedback-survey-rating-1 = 1
wg-feedback-survey-rating-2 = 2
wg-feedback-survey-rating-3 = 3
wg-feedback-survey-rating-4 = 4
wg-feedback-survey-rating-5 = 5
wg-feedback-survey-issues = Did you run into any issues?
wg-feedback-survey-issues-placeholder = Did anything break or behave unexpectedly?
wg-feedback-survey-frustrations = Did anything frustrate you?
wg-feedback-survey-frustrations-placeholder = Anything that annoyed you or got in the way.
wg-feedback-survey-note = [color=#999999]Check My reports in the game menu for replies from staff.[/color]
wg-feedback-survey-sent = [color=#7fd17f]Sent as #{ $id }. Thank you.[/color]
wg-feedback-survey-stored-title = Shift survey: { $rating }/{ $max }
wg-feedback-error-rating = Pick how much you enjoyed it.
wg-feedback-error-survey-done = You've already sent a survey this round.
wg-feedback-admin-notice = { $player } sent { $kind } #{ $id }: { $title }
