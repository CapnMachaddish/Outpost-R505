# A ring on the floor, two people, a bell, and what the loser owes.
wg-oni-ring-verbs = Call into the Ring
wg-oni-ring-verb-carry = Loser Carries the Winner
wg-oni-ring-verb-serve = Loser Serves the Winner a Drink
wg-oni-ring-verb-title = Winner Takes a Title
wg-oni-ring-verb-desc = Draw a ring and fight for up to 90 seconds. Blows between you two cost stamina and leave no wounds. Step out, fall or run dry and you lose. Both of you need empty hands or the same training weapon.

wg-oni-ring-drawing = You begin to draw a ring for yourself and { THE($target) }.
wg-oni-ring-called = { $forfeit ->
    [Carry] { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "call", "calls") } { THE($target) } into the ring! The loser carries the winner around the room.
    [Serve] { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "call", "calls") } { THE($target) } into the ring! The loser serves the winner a drink.
   *[Title] { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "call", "calls") } { THE($target) } into the ring! The winner takes a title.
}
wg-oni-ring-bow = bows to { THE($target) }.
wg-oni-ring-bell = Ding! Fight!
wg-oni-ring-won = wins in the ring against { THE($target) }.
wg-oni-ring-won-popup = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "beat", "beats") } { THE($target) }!
wg-oni-ring-draw = Neither { THE($user) } nor { THE($target) } gives way. It's a draw.
wg-oni-ring-light-only = One hand behind your back: light blows only against them.

# What calls a bout off.
wg-oni-ring-off = The bout is off.
wg-oni-ring-not-in-it = Someone isn't standing in the ring. The bout is off.
wg-oni-ring-armed = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "reach", "reaches") } for something that has no place in a ring. The bout is off!
wg-oni-ring-real-blow = { CAPITALIZE(THE($user)) } drew blood. The bout is off!
wg-oni-ring-outsider = { CAPITALIZE(THE($user)) } got in the way. The bout is off!

# Why there is no bout.
wg-oni-ring-busy = You have a ring drawn already.
wg-oni-ring-called-already = You called { THE($target) } a moment ago. Give it a minute.
wg-oni-ring-unheard = { CAPITALIZE(THE($target)) } { CONJUGATE-BASIC($target, "take", "takes") } no notice.
wg-oni-ring-unfit = You need to be on your feet and fresh, with nothing in your hands but a training weapon.
wg-oni-ring-no-floor = There is no floor here to draw on.
wg-oni-ring-spared = You were in the ring with { THE($target) } a while ago. Give it time.
wg-oni-ring-too-late = You can't fight in the ring now.
wg-oni-ring-uneven = You both need empty hands, or the same kind of training weapon.

wg-oni-ring-alert-name = Called into the Ring
wg-oni-ring-alert-carry = Click to accept. Blows in the ring cost stamina and leave no wounds. Step out, fall or run dry and you lose. The loser carries the winner once around the room. Leaving this costs nothing.
wg-oni-ring-alert-serve = Click to accept. Blows in the ring cost stamina and leave no wounds. Step out, fall or run dry and you lose. The loser serves the winner a drink. Leaving this costs nothing.
wg-oni-ring-alert-title = Click to accept. Blows in the ring cost stamina and leave no wounds. Step out, fall or run dry and you lose. The winner takes a title of their choice, which people see for 10 minutes. Leaving this costs nothing.

# What the loser owes.
wg-oni-forfeit-owed = { $forfeit ->
    [Carry] You owe { THE($target) } a ride. Carry them once around the room.
    [Serve] You owe { THE($target) } a drink. Serve them one.
   *[Title] You owe { THE($target) } a title. Call them by the one they choose.
}
wg-oni-forfeit-due = { $forfeit ->
    [Carry] { CAPITALIZE(THE($target)) } owes you a ride around the room.
    [Serve] { CAPITALIZE(THE($target)) } owes you a drink.
   *[Title] { CAPITALIZE(THE($target)) } owes you a title. Choose it.
}
wg-oni-forfeit-settled = { CAPITALIZE(THE($user)) } { CONJUGATE-HAVE($user) } paid up. { CAPITALIZE(THE($target)) } { CONJUGATE-BASIC($target, "call", "calls") } it even.
wg-oni-forfeit-refused = { CAPITALIZE(THE($user)) } { CONJUGATE-BASIC($user, "refuse", "refuses") } to pay { THE($target) } what { SUBJECT($user) } lost!
wg-oni-forfeit-refused-examine = { CAPITALIZE(SUBJECT($user)) } lost in the ring and wouldn't pay up.
wg-oni-forfeit-alert-name = You Owe a Forfeit
wg-oni-forfeit-alert-desc = You lost in the ring. Pay what you agreed to. Click to refuse. Nothing makes you pay, but for 10 minutes people see that you wouldn't.
wg-oni-due-alert-name = You Are Owed a Forfeit
wg-oni-due-alert-desc = You won in the ring. Click when you are satisfied, or to choose your title.

# A title from the ring.
wg-oni-title-window = Your Title
wg-oni-title-prompt = What should they call you for 10 minutes?
wg-oni-title-taken = From now on it's "{ $title }" for { THE($user) }!
wg-oni-title-dropped = You put down your title.
wg-oni-title-empty = A title needs letters.
wg-oni-title-not-owed = Nobody owes you a title now.
wg-oni-title-examine = { CAPITALIZE(SUBJECT($user)) } won the title "{ $title }" in the ring.
wg-oni-title-verb-remove = Remove the Title "{ $title }"
wg-oni-title-alert-name = A Title from the Ring
wg-oni-title-alert-desc = People see the title you won when they look at you. It fades 10 minutes after you took it. Click to put it down.
