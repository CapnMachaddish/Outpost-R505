## Server lines in the ahelp

wg-ahelp-ticket-closed-staff = [color=#7fd48a]{ $staff } closed { $number ->
    [0] the ticket
   *[other] ticket #{ $number }
} as { $state }.[/color]
wg-ahelp-ticket-closed-player-rejected = Staff have closed your ahelp: it isn't something staff can act on. If you think that's wrong, send another message with more detail.
wg-ahelp-ticket-closed-player-ic = Staff have closed your ahelp as an in-character matter. Sort it out in character; send another message if anything breaks the rules.
wg-ahelp-ticket-round-end-closer = Round end
wg-ahelp-ticket-closed-by-player-staff = [color=#7fd48a]{ $staff } closed their own { $number ->
    [0] ticket
   *[other] ticket #{ $number }
}.[/color]
wg-ahelp-ticket-closed-player-self = You closed your ahelp ticket. Send another message if you need staff again.
wg-ahelp-unstick-no-body = [color=#ffb347]Can't unstick: the player isn't in a body.[/color]
wg-ahelp-unstick-done = [color=#7fd48a]{ $staff } unstuck the player: { $result }[/color]
wg-ahelp-unstick-failed = [color=#ffb347]{ $staff } tried to unstick the player: { $result }[/color]
wg-ahelp-id-no-body = [color=#ffb347]Can't provide an ID: the player isn't in a body.[/color]
wg-ahelp-id-done = [color=#7fd48a]{ $staff } provided the player's ID: { $result }[/color]
wg-ahelp-id-failed = [color=#ffb347]{ $staff } couldn't provide the player's ID: { $result }[/color]
wg-ahelp-id-player = Staff put your ID and PDA in your hands.
wg-ahelp-ticket-stale = [color=#ffb347]{ $number ->
    [0] This ticket
   *[other] Ticket #{ $number }
} has waited { $minutes } min without a staff reply.[/color]
wg-ahelp-assist-line = [color=#ffb347]{ $staff } asked the other staff for help with this ticket.[/color]
wg-ahelp-assist-chat = { $staff } asks for help with { $number ->
    [0] a ticket
   *[other] ticket #{ $number }
} from { $player }.
wg-ahelp-assist-chat-wrapped = [color=#ffb347]{ $text }[/color] [ahelpticket={ $key }/]
wg-ahelp-loadout-none = [color=#ffb347]No loadout to give: the player needs a body, a job and a loadout picked for it.[/color]
wg-ahelp-loadout-repriced = [color=#ffb347]The loadout costs { $price } thalers now, not the { $quoted } shown, so nothing was given or charged. Open Provide loadout again.[/color]
wg-ahelp-loadout-broke = [color=#ffb347]The player can't afford their loadout ({ $price } thalers), so nothing was given.[/color]
wg-ahelp-loadout-given = [color=#7fd48a]{ $staff } gave the player their loadout ({ $count } items){ $charged ->
    [0] {" "}for free
   *[other] , charging them { $charged } thalers
}.[/color]
wg-ahelp-assist-cooldown = You asked for help with this ticket a moment ago; ask again in { $seconds } s.
wg-ahelp-assist-nobody = No other staff who see this ticket are online to ask.
wg-ahelp-guide-shared = [color=#8fb8ff]{ $staff } shared the guidebook page "{ $title }":[/color] [wgguide="{ $id }"/]
wg-ahelp-setting-shared = [color=#8fb8ff]{ $staff } shared a setting:[/color] [wgsetting="{ $key }"/]
wg-ahelp-loadout-player = Staff gave you your job loadout again ({ $count } items){ $charged ->
    [0] .
   *[other] ; { $charged } thalers were taken from your bank.
}

## Ticket panel

wg-ahelp-tickets-title = Admin Help Tickets
wg-ahelp-tickets-search-placeholder = Names or ticket numbers
wg-ahelp-tickets-filter-mine = Mine
wg-ahelp-tickets-filter-online = Online
wg-ahelp-tickets-filter-notes = Has notes
wg-ahelp-tickets-filter-closed = Show closed
wg-ahelp-tickets-group-unclaimed = Unclaimed
wg-ahelp-tickets-group-mine = Mine
wg-ahelp-tickets-group-claimed = Claimed by others
wg-ahelp-tickets-group-closed = Closed this round
wg-ahelp-tickets-empty = No tickets this round.
wg-ahelp-tickets-none-selected =
    Pick a ticket, or use the Message verb
    on a player to start one.
wg-ahelp-tickets-number = #{ $number }
wg-ahelp-tickets-number-pending = #…
wg-ahelp-tickets-age = { $minutes ->
    [0] now
   *[other] { $minutes }m
}
wg-ahelp-tickets-claim = Claim
wg-ahelp-tickets-unclaim = Unclaim
wg-ahelp-tickets-resolve = Resolve
wg-ahelp-tickets-reject = Reject
wg-ahelp-tickets-ic = IC issue
wg-ahelp-tickets-reopen = Reopen
wg-ahelp-tickets-macros = Macros
wg-ahelp-tickets-admin-only = Admin only
wg-ahelp-tickets-play-sound = Play sound
wg-ahelp-tickets-state-Open = Open
wg-ahelp-tickets-state-Claimed = Claimed
wg-ahelp-tickets-state-Resolved = Resolved
wg-ahelp-tickets-state-Rejected = Rejected
wg-ahelp-tickets-state-IcIssue = IC issue
wg-ahelp-tickets-state-ClosedRoundEnd = Closed at round end
wg-ahelp-tickets-state-ClosedByPlayer = Closed by the player
wg-ahelp-tickets-header = { $number } · { $state }{ $assignee ->
    [none] {""}
   *[other] {" "}· { $assignee }
}
wg-ahelp-tickets-collision = { $name } is also replying.
wg-ahelp-tickets-offline = offline
wg-ahelp-tickets-section-ticket = Ticket
wg-ahelp-tickets-section-player = Player
wg-ahelp-tickets-section-ships = Ships
wg-ahelp-tickets-claim-tooltip = Takes the ticket. The player sees that you are on it.
wg-ahelp-tickets-unclaim-tooltip = Puts the ticket back as unclaimed. The player sees it is waiting for staff again.
wg-ahelp-tickets-reopen-tooltip = Opens the closed ticket again and claims it. The player sees that you are on it.
wg-ahelp-tickets-close-tooltip = Closes the ticket. The player is told: "{ $message }"
wg-ahelp-tickets-assist = Assistance
wg-ahelp-tickets-assist-tooltip = Pings the other staff online with a sound and a chat link to this ticket.
wg-ahelp-tickets-export = Export .txt
wg-ahelp-tickets-export-tooltip = Saves this conversation to a text file.
wg-ahelp-tickets-viewers = Viewing: { $names }
wg-ahelp-tickets-ship-tooltip = Open { $ship } in Shipmaster
wg-ahelp-tickets-ship-jump = Jump
wg-ahelp-tickets-ship-jump-tooltip = Puts you aboard this ship, as Shipmaster's jump does.
wg-ahelp-tickets-section-actions = Quick actions
wg-ahelp-tickets-case-file = Case file
wg-ahelp-tickets-case-file-tooltip = Shows the case files beside the ticket, to collect evidence and paste it to the player.
wg-ahelp-export-header = Ticket #{ $number } · round { $round } · { $character } ({ $username }) · { $state }
wg-ahelp-export-scope = Every ahelp line with this player this round follows, from this ticket and any others.
wg-ahelp-assist-link = [Open ticket]
wg-ahelp-chat-placeholder = Type a message and press Enter
wg-ahelp-chat-send = Send
wg-ahelp-chat-seen = Seen
wg-ahelp-chat-unseen = Not seen yet
wg-ahelp-chat-viewing = Viewing: { $names }
wg-ahelp-chat-viewing-nobody = No other staff viewing
wg-ahelp-tickets-filtered = No tickets match these filters.
wg-ahelp-tickets-link-gone =
    That ticket isn't in this round any more.
    Find it with Ticket history or the search box.
wg-ahelp-ticket-link-missing = There is no ticket #{ $number }.
wg-ahelp-tickets-row-assignee = Claimed by { $name }
wg-ahelp-tickets-row-notes = Has staff notes
wg-ahelp-tickets-reopen-blocked = The player has another ticket open; close that one before reopening this.
wg-ahelp-chat-placeholder-closed = This ticket is closed: sending opens a new one
wg-ahelp-action-unavailable = The player is offline or not in a body.
wg-ahelp-macro-confirm = { $name }: { $does }
wg-ahelp-macro-does-reply = replies to the player
wg-ahelp-macro-does-note = adds a staff note
wg-ahelp-macro-does-Claim = claims the ticket
wg-ahelp-macro-does-Unclaim = unclaims the ticket
wg-ahelp-macro-does-Resolve = resolves the ticket
wg-ahelp-macro-does-Reject = rejects the ticket
wg-ahelp-macro-does-IcIssue = closes it as an IC issue
wg-ahelp-macro-does-Reopen = reopens the ticket
wg-ahelp-macro-does-command = runs a command
wg-ahelp-macro-send = Send
wg-ahelp-macro-cancel = Cancel

## Player card

wg-ahelp-card-playtime = Playtime: { $hours }h{ $new ->
    [true] {" "}(new player)
   *[false] {""}
}
wg-ahelp-card-antag = Antagonist
wg-ahelp-card-notes = Notes: { $notes } · Bans: { $bans }
wg-ahelp-card-bank = Bank: { $bank }
wg-ahelp-card-tickets = Previous tickets: { $count }
wg-ahelp-card-loading = Loading…

## Quick actions

wg-ahelp-action-follow = Follow
wg-ahelp-action-respawn = Respawn
wg-ahelp-action-aheal = Aheal
wg-ahelp-action-notes = Notes
wg-ahelp-action-bans = Bans
wg-ahelp-action-ban = Ban
wg-ahelp-action-kick = Kick
wg-ahelp-action-logs = Logs
wg-ahelp-action-investigate = Investigate
wg-ahelp-action-player-panel = Player panel
wg-ahelp-action-loadout = Provide loadout
wg-ahelp-action-unstick = Unstick
wg-ahelp-action-bring = Bring here
wg-ahelp-action-bring-tooltip = Teleports the player to you. Click twice.
wg-ahelp-action-unstick-tooltip = Moves the player out of whatever they're stuck in, to the nearest clear floor, as their own Unstick me does but without its cooldown. Click twice.
wg-ahelp-action-loadout-tooltip = Gives the player their job loadout again, free or charged to their bank.
wg-ahelp-action-id = Provide ID/PDA
wg-ahelp-action-id-tooltip = Finds the player's own ID wherever it is, puts it back in its PDA (or an empty one of theirs, or a new one) and puts it in their hands. If the card is gone, prints a new pair with the same name, job and access. Click twice.

## Provide loadout

wg-ahelp-loadout-title = Provide loadout
wg-ahelp-loadout-checking = Checking { $player }'s loadout and what it costs…
wg-ahelp-loadout-none-client = { $player } has no loadout to give right now: they need a body, a job and a loadout picked for it.
wg-ahelp-loadout-prompt = Give { $player } the loadout they picked for their job? { $price ->
    [0] It costs nothing.
   *[other] It costs { $price } thalers.
}
wg-ahelp-loadout-free = Give for free
wg-ahelp-loadout-charge = { $price ->
    [-1] Charge the player
   *[other] Charge the player ({ $price })
}
wg-ahelp-loadout-cancel = Cancel

## Guidebook links

wg-ahelp-guide-button = Guidebook
wg-ahelp-guide-button-tooltip = Share a guidebook page with the player as a link they can open.
wg-ahelp-guide-title = Share a guidebook page
wg-ahelp-guide-search = Search pages
wg-ahelp-guide-hint = Pick a page to post it in the ticket.
wg-ahelp-guide-none = No pages match.
wg-ahelp-guide-link = [Open in guidebook: { $title }]

## Setting links

wg-ahelp-setting-button = Setting
wg-ahelp-setting-button-tooltip = Share a setting with the player as a link that opens Options on it.
wg-ahelp-setting-title = Share a setting
wg-ahelp-setting-search = Search settings or tabs
wg-ahelp-setting-hint = Pick a setting to post it in the ticket.
wg-ahelp-setting-none = No settings match.
wg-ahelp-setting-link = [Open in Options: { $label }]
wg-ahelp-setting-link-gone = (a setting that is no longer in Options)

## History and search

wg-ahelp-history-title = Ticket history
wg-ahelp-history-search-title = Tickets matching "{ $text }"
wg-ahelp-history-ticket-title = Ticket #{ $number }
wg-ahelp-history-entry = #{ $number } · R{ $round } · { $username } · { $state } · { $date }
wg-ahelp-history-empty = Nothing found.
wg-ahelp-history-line = [color=gray]{ $time }[/color] { $source ->
    [staff] [color=#ff6b6b]{ $author }[/color]
    [discord] [color=#8fa3ff]{ $author } (Discord)[/color]
    [system] [color=gray]{ $author }[/color]
   *[player] { $author }
}{ $adminOnly ->
    [true] {" "}[color=#ffb347](admin only)[/color]
   *[false] {""}
}: { $text }

## Player side

wg-ahelp-player-form-message = What happened? Who, where and when helps staff most.
wg-ahelp-player-form-submit = Submit ticket
wg-ahelp-player-closed = This ticket is closed. Write again to open a new one, or press New ticket.
wg-ahelp-player-new-ticket = New ticket
wg-ahelp-player-close = Close ticket
wg-ahelp-player-close-confirm = Click again to close
wg-ahelp-player-close-tooltip = Close this ticket once your issue is sorted. Staff see that you closed it yourself.
wg-ahelp-player-new-ticket-open = Your ticket is still open. Write in it to add to it.
wg-ahelp-player-export-header = Ticket #{ $number }
wg-ahelp-player-status = Ticket { $number ->
    [0] (being filed)
   *[other] #{ $number }
}: { $state ->
    [Open] waiting for staff
    [ClosedByPlayer] you closed it
    [Claimed] { $handler ->
        [none] staff are on it
       *[other] { $handler } is on it
    }
   *[other] closed
}

## Provide ID/PDA (WGIdReissueSystem.Provide)

wg-id-provide-no-player = The player isn't in a body.
wg-id-provide-no-record = No card of theirs is left and nothing is known of their ID to print from.
wg-id-provide-printed = Their card was gone, so a new ID and PDA were printed into their hands{ $moved ->
    [0] .
   *[other] , with the papers of { $moved } docked ships.
}
wg-id-provide-returned = Their ID, back in its PDA, is in their hands.
wg-id-provide-new-pda = Their ID is in their hands, in a new PDA, since their old one was gone.

## Player Panel
wg-ahelp-assist-section = Help
wg-ahelp-assist-unstick = Unstick
wg-ahelp-assist-unstick-tooltip = Moves the player out of whatever they're stuck in, to the nearest clear floor.
wg-ahelp-assist-id = Provide ID/PDA
wg-ahelp-assist-id-tooltip = Finds the player's own ID, puts it back in its PDA and puts it in their hands. If the card is gone, prints a new pair.
wg-ahelp-assist-loadout = Provide Loadout
wg-ahelp-assist-not-in-body = The player has to be connected and in their body for that.
