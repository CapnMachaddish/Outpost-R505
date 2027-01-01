wg-program-batch = Batch
wg-program-batch-desc = Do one job with a tool and you do it again on the next matching thing beside you, up to 12 times. You pay for each one. It stops when you move, are hit or put the tool away. Building, welding and mending only.
wg-program-two-hands = Two Hands
wg-program-two-hands-desc = Start a job in one hand, swap hands and start another. Both take half as long again. Building, welding and mending only, and never in combat mode.
wg-program-heat-routing = Heat Routing
wg-program-heat-routing-desc = Overclock heat goes into an arm or leg you pick and not your chest. Once that limb is red hot its servos burn out, and the heat goes to your chest again. If the heat into it stops for any reason, no limb takes more for 3 minutes.
wg-program-brownout = Brownout
wg-program-brownout-desc = You draw a quarter of your power while you stay still.

wg-software-stick-examine = It holds [color=#ffb000]{ $program }[/color], a program for a Synth, an IPC or a Protogen. It takes { $blocks ->
    [one] { $blocks } block
    *[other] { $blocks } blocks
  } of memory.
wg-software-stick-no-core = Only a Synth, an IPC or a Protogen can read this in.
wg-software-stick-known = You know this program already.
wg-software-stick-read = You read in { $program }. The stick is blank now.

wg-software-loaded = { $program } is running.
wg-software-closed = { $program } is closed.
wg-software-busy = You're loading another program.
wg-software-full = There isn't enough memory left for that. Close something first.
wg-software-needs-chassis = That program needs a chassis, with a power cell and servos. Your body is flesh.
wg-software-needs-food = A body of flesh pays for programs in food, and you don't eat.
wg-software-starving = You're starving. Eat something before you run a program.
wg-software-starved = You're starving, and your programs close.
wg-software-batch-done = Batch stops after { $count } jobs.
wg-software-heat-wait = A limb took heat less than { $minutes } minutes ago. You can't pick another yet.
wg-software-heat-ruined = The servos in your { $part } burn out!

wg-software-offer-radio = I have a copy of { $program } to give away. Ask me for it in your Software list.
wg-software-offer-wait = You've only just offered one. Give it half a minute.
wg-software-offer-gone = That offer is gone.
wg-software-no-trinary = Copies go over Trinary, and you have no such channel built in.
wg-software-ask = { $name } asks over Trinary for a copy of { $program }. Click the alert to send it.
wg-software-ask-sent = You ask for a copy.
wg-software-ask-busy = No answer yet. Try again in a little while.
wg-software-copy-start = The copy begins. It takes a minute.
wg-software-copy-busy = One copy at a time.
wg-software-copy-done = You have a copy of { $program } now.
wg-software-copy-sent = Your copy got through.
wg-software-copy-stopped = The copy was stopped.
wg-software-copy-lost = The link is gone, and the copy with it.

wg-software-alert-name = Program Request
wg-software-alert-desc = Someone asks for a copy of the program you offer. Click to send it over Trinary, or leave it alone to say no.

# The section on the chassis panel, and in a window of its own for a Protogen of flesh. Caps, like the rest of the panel.
wg-software-window = Programs
wg-software-ui-heading = SOFTWARE
wg-software-ui-memory = MEMORY { $gauge } { $used } OF { $max } BLOCKS
wg-software-ui-tip-memory = A program takes 5 seconds to load. Each one but Brownout adds a quarter to your draw. A reboot closes them all. You find more on data sticks: use one in your hand to read it in.
wg-software-ui-tip-memory-flesh = A program takes 5 seconds to load. Each one makes you hungry as fast again, and they all close when you starve. You find more on data sticks: use one in your hand to read it in.
wg-software-ui-empty = NO PROGRAMS YET. USE A PROGRAM STICK TO READ ONE IN.
wg-software-ui-needs-chassis = NEEDS A CHASSIS
wg-software-ui-needs-food = NEEDS FOOD
wg-software-ui-starving = TOO HUNGRY
wg-software-ui-loading = LOADING { $program }: { $seconds } S
wg-software-ui-idle = READY
wg-software-ui-program = { $program } ({ $blocks })
wg-software-ui-running = RUNNING
wg-software-ui-closed = CLOSED
wg-software-ui-load = LOAD
wg-software-ui-close = CLOSE
wg-software-ui-tip-load = Loads or closes this program.
wg-software-ui-offer = OFFER
wg-software-ui-unoffer = TAKE BACK
wg-software-ui-tip-offer = Tells everyone on Trinary that they can ask you for a copy. You're asked again before one is sent. You keep yours.
wg-software-ui-heat = HEAT GOES TO: { $limb }
wg-software-ui-heat-none = YOUR CHEST
wg-software-ui-heat-next = NEXT LIMB
wg-software-ui-tip-heat = Picks the next arm or leg to take your overclock heat. A leg heats up by itself while you overclock, so an arm lasts longer.
wg-software-ui-copying = COPYING { $program } FROM { $name }: { $seconds } S
wg-software-ui-stop = STOP
wg-software-ui-tip-stop = Stops the copy.
wg-software-ui-offers = ON OFFER OVER TRINARY
wg-software-ui-unlinked = NO TRINARY CHANNEL: YOU CAN'T SHARE PROGRAMS
wg-software-ui-tip-unlinked = Copies go over the Trinary radio channel, and it has to be built into your body.
wg-software-ui-offer-line = { $program } FROM { $name }
wg-software-ui-ask = ASK
wg-software-ui-tip-ask = Asks for a copy. If they agree, it takes a minute.
