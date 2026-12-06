## Server

wg-case-default-title = Case { $number }
wg-case-ticket-title = Ticket #{ $number } · { $name }
wg-case-paste-header = Evidence from staff ({ $count ->
    [one] 1 entry
   *[other] { $count } entries
}):
wg-case-paste-hidden = [hidden]
wg-case-paste-deleted = [deleted]

## Panel

wg-case-panel-title = Case file
wg-case-new = New
wg-case-new-tooltip = Starts a case file. Every staffer with log access can see it and add to it this round.
wg-case-archive = Archive
wg-case-archive-tooltip = Opens case files from past rounds. They can be read and pasted from, not changed.
wg-case-archive-open = Open
wg-case-archive-none = No past case files
wg-case-archive-pick = Pick a past round
wg-case-archive-round = Round { $round }
wg-case-pick = Pick a case file
wg-case-pick-live = { $title } ({ $count })
wg-case-pick-archived = R{ $round } · { $title } ({ $count })
wg-case-title-placeholder = Case title
wg-case-title-tooltip = Press Enter to rename the file.
wg-case-info = By { $owner } · { $count ->
    [one] 1 entry
   *[other] { $count } entries
} · round { $round }{ $ticket ->
    [0] {""}
   *[other] {" "}· ticket #{ $ticket }
}{ $archived ->
    [true] {" "}· archived
   *[false] {""}
}
wg-case-none = No case files this round. Press New to start one.
wg-case-none-open = Pick a case file above, or press New.
wg-case-empty = Nothing here yet. Add logs and reports from the Log Investigator, or write a note below.
wg-case-empty-archived = This archived file is empty.
wg-case-note-placeholder = Write a note and press Enter
wg-case-note-add = Add note
wg-case-pick-all = Pick all
wg-case-paste = Paste { $count } into ticket
wg-case-paste-tooltip = Posts the picked entries in this ticket as your reply. Entity ids and other players' usernames are taken out; character names stay.
wg-case-delete = Delete file
wg-case-delete-tooltip = Deletes this case file for everyone. Click twice.
wg-case-entry-pick = Pick to paste into the ticket
wg-case-entry-by = { $author } · { $time }
wg-case-entry-remove = Take this entry out of the file. Click twice.
wg-case-kind-Log = Log
wg-case-kind-Report = Report
wg-case-kind-Note = Note
