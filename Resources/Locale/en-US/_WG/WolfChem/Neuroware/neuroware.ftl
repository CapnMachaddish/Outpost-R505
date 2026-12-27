ent-WGNeurowareStick = data stick
    .desc = A small data stick with an unlabelled port and a sampling pin. This one looks blank.

ent-WGNeurowareStickWhiteline = data stick (Whiteline)
    .desc = A data stick with a hand-written label. The port only fits a synthetic's maintenance jack.

ent-WGNeurowareStickNullLoop = data stick (Null Loop)
    .desc = A data stick with a hand-written label. The port only fits a synthetic's maintenance jack.

ent-WGNeurowareStickBurst = data stick (Burst)
    .desc = A data stick with a hand-written label. The port only fits a synthetic's maintenance jack.

ent-WGNeurowareStickRedline = data stick (Redline)
    .desc = A data stick with a hand-written label. The port only fits a synthetic's maintenance jack.

ent-WGNeurowareStickDamper = data stick (Damper)
    .desc = A data stick with a hand-written label. The port only fits a synthetic's maintenance jack.

ent-WGNeurowareStickChoir = data stick (Choir.sig)
    .desc = A data stick with a hand-written label. The port only fits a synthetic's maintenance jack.

ent-WGNeurowareStickHalo = data stick (Halo)
    .desc = A data stick with a hand-written label. The port only fits a synthetic's maintenance jack.

ent-WGNeurowareStickIdle = data stick (Idle)
    .desc = A data stick with a hand-written label. The port only fits a synthetic's maintenance jack.

ent-WGNeurowareStickBooze = data stick ({ wg-neuroware-booze })
    .desc = A mass-market bar program on a cheap stick, sold wherever drinks are. The port only fits a synthetic's maintenance jack.

ent-WGNeurowareStickBoozeVintage = data stick ({ wg-neuroware-booze-vintage })
    .desc = A bar program from a better decade, copied off the jukebox of a place that isn't there any more. The label has gone soft from handling.

ent-WGNeurowareStickBoozeReserve = data stick ({ wg-neuroware-booze-reserve })
    .desc = A numbered build in a navy case, the kind a captain keeps in the desk drawer for good news and very bad news.

ent-WGNeurowareStickBoozeRotgut = data stick ({ wg-neuroware-booze-rotgut })
    .desc = Somebody compiled this at home. The tape on it says it is fine.

ent-WGNeurowareStickSmoke = data stick ({ wg-neuroware-smoke })
    .desc = A small program that scratches the itch, five smokes to a stick. The port only fits a synthetic's maintenance jack.

ent-WGNeurowareStickSmokeMenthol = data stick ({ wg-neuroware-smoke-menthol })
    .desc = A minty build. The coolant doesn't get any colder, but try telling the chassis that.

ent-WGNeurowareStickSmokePremium = data stick ({ wg-neuroware-smoke-premium })
    .desc = A slow, expensive smoke in a leather-look case. Comes with the urge to lean on things.

ent-WGNeurowareStickPersonal = pocket stick
    .desc = A refillable data stick in a worn steel case, carried like a hip flask. Use it on a drink or a smoke to read it in. When it runs out it wipes itself for the next one. It takes legal programs only, and nothing copies off it.

ent-WGNeurowareStickViceSpawner = random drink or smoke stick spawner
    .desc = Spawns one of the unusual drinks and smokes for synthetics.
    .suffix = Neuroware

wg-neuroware-stick-blank = The stick is blank.
wg-neuroware-stick-spent = The stick has no loads left.
wg-neuroware-stick-examine = It holds [color=violet]{ $program }[/color] at { $integrity }% integrity, with { $loads ->
    [one] one load
   *[other] { $loads } loads
} left.
wg-neuroware-stick-dose = One use gives { $percent ->
    [25] a quarter of a load
    [50] half a load
    [100] a full load
   *[other] { $percent }% of a load
}.
wg-neuroware-stick-wiped = The stick runs out and wipes itself clean.
wg-neuroware-dose-verb = { $percent ->
    [25] Quarter load
    [50] Half load
    [100] Full load
   *[other] { $percent }% of a load
}
wg-neuroware-dose-verb-next = Switch to { $percent ->
    [25] a quarter load
    [50] half a load
    [100] a full load
   *[other] { $percent }% of a load
}
wg-neuroware-dose-set = You set the stick to { $percent ->
    [25] a quarter load
    [50] half a load
    [100] a full load
   *[other] { $percent }% of a load
}.
wg-neuroware-no-port = { CAPITALIZE(THE($target)) } has no port for this.
wg-neuroware-load-target = { CAPITALIZE(THE($user)) } is plugging something into your maintenance jack!
wg-neuroware-copy-done = You copy the program onto the blank stick.
wg-neuroware-copy-fail = You need a loaded stick and a blank one.
wg-neuroware-copy-short = A copy takes a full load, and there is less than one left.
wg-neuroware-copy-locked = The stick is locked to one owner and won't copy.
wg-neuroware-legal-only = This stick only takes legal programs.
wg-neuroware-encode-done = The stick reads { THE($source) } in and writes it down as { $program }.
wg-neuroware-encode-short = There is too little in { THE($source) } for the stick to read.

trait-wg-neural-jack-name = Neural Jack
trait-wg-neural-jack-desc = Somebody wired a synthetic's maintenance jack into your skull. You can run the data sticks synthetics use for drugs, drinks and smokes, with the same highs, crashes, habits and overdoses, and a damaged stick glitches you as it would them. Ordinary drugs still work on you too, so the two add up.

## Synthetic HUD lines

wg-neuroware-advice = A panel reboot clears running software.
wg-neuroware-crash-fault = POST-RUN THROTTLE ACTIVE
wg-neuroware-habit-loop = HABIT LOOP: process not found
wg-neuroware-false-fault-1 = SECTOR 0 CHECKSUM MISMATCH
wg-neuroware-false-fault-2 = COOLANT LOOP RUPTURE
wg-neuroware-false-fault-3 = MOTOR CORTEX UNRESPONSIVE

# A variant doesn't take its parent's name from here, so each names it.
ent-WGNeurowareStickWhitelineCopy = { ent-WGNeurowareStickWhiteline }
    .desc = { ent-WGNeurowareStickWhiteline.desc }
ent-WGNeurowareStickNullLoopCopy = { ent-WGNeurowareStickNullLoop }
    .desc = { ent-WGNeurowareStickNullLoop.desc }
ent-WGNeurowareStickBurstCopy = { ent-WGNeurowareStickBurst }
    .desc = { ent-WGNeurowareStickBurst.desc }
ent-WGNeurowareStickHaloCopy = { ent-WGNeurowareStickHalo }
    .desc = { ent-WGNeurowareStickHalo.desc }
ent-WGNeurowareStickIdleCopy = { ent-WGNeurowareStickIdle }
    .desc = { ent-WGNeurowareStickIdle.desc }
