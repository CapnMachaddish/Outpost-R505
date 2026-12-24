# A machine person puts someone through on its radio.
wg-ipc-patch-verb-category = Offer a Line
wg-ipc-patch-verb-desc = Offer them a line on this channel. If they accept, what they say aloud goes out on it for a minute.
wg-ipc-patch-alert-name = A Line on the Radio
wg-ipc-patch-alert-desc = Someone beside you offers to put you through on their radio. Click to accept. What you say aloud then goes out on their channel for a minute. Whispers stay between you.

wg-ipc-patch-offer-self = You offer { THE($guest) } a line on { $channel }.
wg-ipc-patch-offer-guest = { CAPITALIZE(THE($host)) } offers you a line on { $channel }. Click the icon to accept.
wg-ipc-patch-asked = { CAPITALIZE(THE($guest)) } has been asked already.
wg-ipc-patch-failed = { CAPITALIZE(THE($host)) } can't open the line now.

wg-ipc-patch-busy = Your line is open already.
wg-ipc-patch-soon = Your line needs { $seconds } more seconds before it can open again.
wg-ipc-patch-no-channel = Your radio doesn't have that channel.
wg-ipc-patch-no-charge = Your cell doesn't have enough charge for a line.
wg-ipc-patch-hungry = You're too hungry to power a line. Eat something first.
wg-ipc-patch-taken = { CAPITALIZE(THE($guest)) } is on another line.
wg-ipc-patch-guest-soon = { CAPITALIZE(THE($guest)) } was on a line just now, and can take another in { $seconds } seconds.
wg-ipc-patch-far = { CAPITALIZE(THE($guest)) } is too far away.

wg-ipc-patch-open-guest = You're on the line for { $seconds } seconds. Stand still and speak up.
wg-ipc-patch-dropped = The line drops those words. Nobody on the channel hears them.
wg-ipc-patch-on-air = ON AIR: { $channel }
wg-ipc-patch-examine = [color=#ff5a5a]ON AIR on { $channel }, with someone on the line.[/color]
wg-ipc-patch-examine-guest = [color=#ff5a5a]ON AIR on { $channel }.[/color]

# Said on the channel itself, and the name on each line that goes out.
wg-ipc-patch-notice-open = Line open. I'm putting someone through, and your replies are played aloud here.
wg-ipc-patch-notice-close = Line closed.
wg-ipc-patch-name = { $guest } (through { $host })

wg-ipc-patch-end-time = The line closes. The minute is up.
wg-ipc-patch-end-moved = The line drops. One of you moved.
wg-ipc-patch-end-power = The line drops. It ran out of power.
wg-ipc-patch-end-channel = The line drops. The channel is gone.
wg-ipc-patch-end-out = The line drops.
