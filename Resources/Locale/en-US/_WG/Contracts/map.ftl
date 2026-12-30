## The board's map view.

wg-contract-view-list = List
wg-contract-view-map = Chart
wg-contract-map-title = SECTOR CHART
wg-contract-map-reach = KYPHRUS SYSTEM · {$km} KM FROM CENTRE
wg-contract-map-band = {$band} · {$km} KM
wg-contract-map-scale = {$km} KM
wg-contract-map-you = YOU
wg-contract-map-cluster = {$count ->
    [one] 1 offer here
   *[other] {$count} offers here
} · zoom in
wg-contract-map-kyphrus = KYPHRUS
wg-contract-map-coda = THE CODA
wg-contract-map-coda-sub = Past {$km} km, FTL fails.
wg-contract-map-coda-sites = CODA SITES · {$near} TO {$far} KM
wg-contract-map-quarantined = QUARANTINED
wg-contract-map-hazard = HAZARD ×{$hazard}
wg-contract-map-per-crate = {$pay}/CRATE
wg-contract-map-goal-percent = {$goal}%
wg-contract-short-thousands = {$amount}k
wg-contract-short-millions = {$amount}M
wg-contract-map-footnote = Worlds are shown on their real orbits and stations at their real distances. Bearings change every shift.

## The board window around the chart.

wg-contract-header-title = CONTRACT BOARD
wg-contract-header-lattice = LATTICE {$standing}/{$count} ANCHORS
wg-contract-header-pda = Contracts app
wg-contract-tab-offers-plain = Offers
wg-contract-tab-accepted-plain = Signed {$count}/{$max}
wg-contract-tab-stories-plain = Stories
wg-contract-page-accepted = Signed
wg-contract-chip-solo = Solo
wg-contract-chip-crew = Crew of {$crew}
wg-contract-chip-owed = Owed {$pay}
wg-contract-chip-cleared = Cleared to {$band}
wg-contract-chip-no-character = No character
wg-contract-chip-on-foot = On foot
wg-contract-chip-no-ship = No ship needed
wg-contract-chip-station = At the station
wg-contract-chip-station-short = Station
wg-contract-chip-tier = Tier {$tier}
wg-contract-chip-story = Story
wg-contract-chip-goal = Sector goal
wg-contract-rail-show = Show
wg-contract-rail-bands = Bands
wg-contract-rail-careers = Careers
wg-contract-rail-tiers = Tier
wg-contract-rail-tier-foot = Tier 0: odd jobs done on foot.
wg-contract-rail-tier-open = Tier {$tier}: open to anyone the contractor will hire.
wg-contract-rail-tier-rank = Tier {$tier}: needs {$rank} standing or better with the contractor.
wg-contract-rail-contractor = Contractor
wg-contract-rail-contractor-all = Every contractor
wg-contract-rail-key = Key
wg-contract-rail-band-to = to {$km} km
wg-contract-rail-band-to-short = to {$km}
wg-contract-rail-band-past = past {$km}
wg-contract-rail-cleared = CLEARED
wg-contract-rail-locked = LOCKED
wg-contract-rail-can-take = Only what I can take now
wg-contract-rail-no-ship = No ship needed
wg-contract-rail-no-ship-tip = Only work you can do on foot from where you are: errands aboard a station, or jobs on the world you're on.
wg-contract-group-station = Station work
wg-contract-group-space = Space
wg-contract-group-planet = Planetside
wg-contract-group-story = Stories
wg-contract-group-goal = Sector goals
wg-contract-key-marker = A job. The number is its tier.
wg-contract-key-story = A story chapter
wg-contract-key-goal = A sector goal
wg-contract-key-site = The site is somewhere inside
wg-contract-key-route = A route between stations
wg-contract-key-orbit = A world's orbit around Kyphrus
wg-contract-key-locked = Locked. Its page says why.
wg-contract-key-accepted = Signed, with its waypoint

## The picked contract's page.

wg-contract-card-hazard = HAZARD PAY ×{$hazard}
wg-contract-card-orbit = Orbits Kyphrus at {$km} km, bearing {$bearing}.
wg-contract-card-chapter = {$story} · CHAPTER {$chapter} OF {$count}
wg-contract-card-chapter-of = Chapter {$chapter} of {$count}
wg-contract-card-goal = {$goal}% of the goal reached
wg-contract-card-pay-each = Each, for a crew of {$crew}
wg-contract-card-pay-solo = Yours, working solo
wg-contract-card-pay-crate = Paid per crate
wg-contract-card-pay-pool = Pool {$pool}.
wg-contract-card-pay-pool-hazard = Pool {$pool}, with {$world}'s hazard pay ×{$hazard}.
wg-contract-card-pay-goal = The top contributors are paid in tiers once the goal is met.
wg-contract-card-where-area = Shown as an area. The exact spot is set once you sign.
wg-contract-card-where-exact = Waypoint set at the exact spot.
wg-contract-card-from-you = From you
wg-contract-card-from = {$km} KM · {$bearing}
wg-contract-card-from-here = You are here
wg-contract-card-time = Time
wg-contract-card-time-minutes = {$minutes} MIN
wg-contract-card-time-left = {$time} LEFT
wg-contract-card-time-round = UNTIL THE SHIFT ENDS
wg-contract-card-need-crew = A crew of {$crew}
wg-contract-card-bonuses = Optional bonuses
wg-contract-card-twist = Complications possible
wg-contract-card-twist-text = Something may go wrong once you're under way. If it does, the job pays extra.
wg-contract-card-twist-fired = Complication
wg-contract-card-rival = Another buyer
wg-contract-card-brief = Brief
wg-contract-card-accept = Sign
wg-contract-card-join = Join the goal
wg-contract-card-taken = Signed. Its waypoint is on your ship's radar.
wg-contract-card-abandon = Abandon
wg-contract-card-abandon-confirm = {$deposit ->
    [0] Press again to abandon
   *[other] Abandon and lose {$pay}?
}
wg-contract-card-favours = {$count ->
    [one] A favour owed
   *[other] {$count} favours owed
}
wg-contract-card-held = Held for you for {$time} more.
wg-contract-card-favour-reroll = Swap it
wg-contract-card-favour-reroll-confirm = Spend a favour?
wg-contract-card-favour-reroll-tip = Costs 1 favour. The contractor swaps this offer for a different job.
wg-contract-card-favour-hold = Hold it
wg-contract-card-favour-hold-confirm = Spend a favour?
wg-contract-card-favour-hold-tip = Costs 1 favour. Nobody else can sign this offer for a while.
wg-contract-card-favour-extend = More time
wg-contract-card-favour-extend-confirm = Spend a favour?
wg-contract-card-favour-extend-tip = Costs 1 favour. Adds a few minutes to the deadline, once per contract.
wg-contract-card-favour-letoff = Let me off
wg-contract-card-favour-letoff-confirm = Spend a favour?
wg-contract-card-favour-letoff-tip = Costs 1 favour. Ends the contract with no standing lost and your deposit returned.
wg-contract-card-done = DONE
wg-contract-card-next = NEXT
wg-contract-card-at-the-end = At the end
wg-contract-details-where = Where
wg-contract-details-need = You need

## With nothing picked.

wg-contract-summary-character = Your character
wg-contract-summary-crew = Crew
wg-contract-summary-crew-aboard = {$crew} aboard
wg-contract-summary-standing = Standing
wg-contract-summary-cleared = Cleared
wg-contract-summary-held = Contracts
wg-contract-summary-held-value = {$held} of {$slots}
wg-contract-summary-first-steps = First steps · {$done} of {$count}
wg-contract-summary-stories = Stories under way
wg-contract-summary-yours = Your contracts
wg-contract-summary-none = None yet.
wg-contract-summary-help = Click a marker to read its offer. Dimmed markers are locked, and their page says what opens them. Zoom out to follow the bands to the Coda.

## The list view.

wg-contract-list-column-offer = Offer
wg-contract-list-column-band = Band
wg-contract-list-column-tier = Tier
wg-contract-list-column-pay = Pay each
wg-contract-list-column-time = Time
wg-contract-list-column-status = Status
wg-contract-list-foot = FOOT
wg-contract-list-minutes = {$minutes} min
wg-contract-list-open = OPEN
wg-contract-list-locked = LOCKED
wg-contract-list-accepted = SIGNED

cmd-wg_contract_map_preview-desc = Opens the contract board's chart on a sample sector, to check how it looks.
cmd-wg_contract_map_preview-help = Usage: wg_contract_map_preview [pda|admin] [small] [shots] [quit]
