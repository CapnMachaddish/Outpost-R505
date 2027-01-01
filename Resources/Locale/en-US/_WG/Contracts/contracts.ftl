## The contract board, its messages and the Contracts PDA app.

wg-contract-board-title = Contract Board
wg-contract-board-name = the contract board
wg-contract-program-name = Contracts
wg-contract-station-unknown = an unlisted station
wg-contract-designation-unknown = (unconfirmed)
wg-contract-thalers = {$amount} {$amount ->
        [one] thaler
       *[other] thalers
    }

wg-contract-rank-hostile = Hostile
wg-contract-rank-distrusted = Distrusted
wg-contract-rank-applicant = Applicant
wg-contract-rank-junior = Junior Contractor
wg-contract-rank-member = Contractor
wg-contract-rank-experienced = Experienced Contractor
wg-contract-rank-senior = Senior Contractor
wg-contract-rank-partner = Partner

wg-contract-category-delivery = Delivery
wg-contract-category-hauling = Hauling
wg-contract-category-supply = Supply
wg-contract-category-mining = Mining
wg-contract-category-bounty = Bounties
wg-contract-category-salvage = Salvage
wg-contract-category-escort = Escort
wg-contract-category-science = Science
wg-contract-category-planetary = Planetside

wg-contract-status-offered = Offered
wg-contract-status-active = In progress
wg-contract-status-completed = Completed
wg-contract-status-failed = Failed
wg-contract-status-abandoned = Abandoned
wg-contract-status-void = Called off

wg-contract-time-left = {$time} left

## Board window

wg-contract-tab-history = History
wg-contract-tab-standing = Standing
wg-contract-rail-entry = {$name} ({$count})
wg-contract-board-slots = {$crew ->
    [1] Solo: {$slots} contract slot. A crew of {$next} can take more jobs.
   *[other] Your crew of {$crew} shares {$slots} contract slots. You get another slot at {$next} members.
} Track them in the Contracts app on your PDA.
wg-contract-board-no-character = Contracts are signed in a character's name. Ghosts can read the board but can't sign.
wg-contract-board-owed = You are owed {$pay} {$pay ->
        [one] thaler
       *[other] thalers
    }. It will be paid when you next open a contracts board.

wg-contract-empty-offers = Nothing on the board matches your filters. New work goes up every few minutes.
wg-contract-empty-accepted = You have no contracts. Any contract board will have work.
wg-contract-empty-search = No contract or contractor by that name here. Clear the search to see the rest.
wg-contract-search = Search contracts
wg-contract-empty-history = Nothing finished yet this shift.

wg-contract-details-none = Pick a contract to read its terms.
wg-contract-details-objectives = OBJECTIVES
wg-contract-details-coordinates = Coordinates: {$x}, {$y}. Enter them on your helm's waypoint panel.
wg-contract-details-terms = TERMS
wg-contract-details-deposit = Deposit

wg-contract-standing-help = Standing carries over, and bad standing drifts back toward neutral each shift. Finish jobs to earn it. Failed or abandoned jobs and working against a contractor lower it. Hostile contractors won't hire you. Distrusted limits you to tier 1. Tier 2 requires Applicant, then each tier needs a higher rank.
wg-contract-standing-absent = {$description} (not in the sector this shift)
wg-contract-standing-progress = {$points} / {$next} to the next rank
wg-contract-standing-max = {$points}: the highest rank
wg-contract-standing-next = Next, {$rank}: {$perks}.
wg-contract-standing-next-plain = Next, {$rank}.
wg-contract-standing-recent = Recent
wg-contract-standing-streak = {$count} in a row · +{$percent}% standing{$regular ->
    [true] {" "}· regular's rate
   *[false] {""}
}
wg-contract-standing-favours = Favours owed
wg-contract-standing-word = Put in a word
wg-contract-standing-word-tip = Costs 1 favour. They vouch for you with the contractor you pick, for some standing there.
wg-contract-standing-surcharge = Charged {$percent}% more at {$station}
wg-contract-standing-refused = Refused service at {$station}

## What a rank opens

wg-contract-perk-tier = {$tier ->
        [0] No work
        [1] Tier 1
       *[other] Tiers 1 to {$tier}
    }
wg-contract-perk-pay = +{$percent}% pay
wg-contract-perk-no-deposit = No deposits
wg-contract-perk-deposit-waived = Deposit waived
wg-contract-perk-first-look = First look at new work
wg-contract-perk-retainer = {$pay} retainer each shift{$count ->
    [1] {""}, if it is your largest
   *[other] {""}, if it is among your {$count} largest
}
wg-contract-perk-regular = Regular's rate +{$percent}%
wg-contract-perk-discount-home = {$percent}% off at {$station}
wg-contract-perk-discount-trade = {$percent}% off {$service}

wg-contract-service-vending = vending machines
wg-contract-service-counter = traders' counters
wg-contract-service-drydock = drydock work
wg-contract-service-vehicles = vehicles
wg-contract-service-medical = medical care
wg-contract-service-deposit = deposit boxes
wg-contract-service-shipyard = ships
wg-contract-details-standing = Your rank

## Why standing changed, as each contractor's card lists it

wg-contract-ledger-finished = {$title}: finished
wg-contract-ledger-beneath = {$title}: finished, beneath your rank
wg-contract-ledger-failed = {$title}: failed
wg-contract-ledger-abandoned = {$title}: abandoned
wg-contract-ledger-bought = {$title}: cargo sold to them
wg-contract-ledger-sold = {$title}: cargo sold to {$buyer}
wg-contract-ledger-harmed = {$title}: worked against them
wg-contract-ledger-mended = Recovered a little since your last shift
wg-contract-ledger-other = Other work for them
wg-contract-ledger-streak = {$title}: finished, {$count} in a row{$beneath ->
    [true] , beneath your rank
   *[false] {""}
}
wg-contract-ledger-mentor = {$title}: brought {$name} along
wg-contract-ledger-word = A word from {$contractor}
wg-contract-ledger-story = {$story}: your part in it
wg-contract-ledger-admin = An adjustment from the board's office

## Favours a contractor owes

wg-contract-favour-earned = {$contractor} owes you a favour: {$why}. {$count ->
    [one] It now owes you 1.
   *[other] It now owes you {$count}.
}
wg-contract-favour-full = {$contractor} would owe you a favour ({$why}), but it already owes you the maximum of {$max}. Call one in first.
wg-contract-favour-lost = Your standing with {$contractor} fell below neutral. {$count ->
    [one] The favour it owed you is gone.
   *[other] The {$count} favours it owed you are gone.
}
wg-contract-favour-why-rank = you reached {$rank}
wg-contract-favour-why-streak = {$count} jobs in a row this shift
wg-contract-favour-why-owed = you took "{$title}" for little pay
wg-contract-favour-why-story = your part in {$story}
wg-contract-favour-none = {$contractor} owes you no favours.
wg-contract-favour-not-open = That offer is already held for someone else. A favour won't change that.
wg-contract-favour-no-reroll = The contractor has nothing else to post right now.
wg-contract-favour-held-already = That offer is already held for you.
wg-contract-favour-hold-rank = A favour can only hold a job you could sign yourself.
wg-contract-favour-reroll-rank = A favour can only swap a job you could sign yourself.
wg-contract-record-loading = Your record is still loading. Try again in a moment.
wg-contract-favour-extended-already = This contract has already been extended with a favour.
wg-contract-favour-no-word = Pick the contractor they should put in a word with.
wg-contract-favour-rival = {$contractor} won't put in a word with {$rival}.
wg-contract-favour-spent-reroll = You called in a favour. "{$old}" came off the board, and "{$title}" went up in its place.
wg-contract-favour-spent-hold = You called in a favour. "{$title}" is held for you alone for {$minutes} minutes.
wg-contract-favour-spent-extend = You called in a favour. "{$title}" has {$minutes} more minutes.
wg-contract-favour-spent-letoff = Your standing with them is unchanged.
wg-contract-favour-spent-word = You called in a favour. {$contractor} put in a word with {$target}: {$points} standing.
wg-contract-reason-let-off = you called in a favour.

## Prices by standing

wg-contract-price-rule = {$rank} rate with {$contractor}
wg-contract-price-surcharge = {$rank} with {$contractor}
wg-contract-price-refused = {$contractor} won't serve you here until your standing with it improves.

wg-contract-pda-title = Contracts
wg-contract-pda-back = ‹ Back to the list
wg-contract-pda-hint = {$offers ->
    [one] {$offers} offer you can see.
   *[other] {$offers} offers you can see.
} {$crew ->
    [1] Solo: {$slots} slot.
   *[other] Crew of {$crew}: {$slots} shared slots.
}

## Why an offer cannot be taken

wg-contract-locked-no-character = You need to be playing a character to sign contracts.
wg-contract-locked-rank = You need to be {$rank} or higher with this contractor.
wg-contract-locked-full = Your crew already holds {$max ->
    [one] its one contract. A bigger crew can hold more.
   *[other] all {$max} of its contracts. A bigger crew can hold more.
}
wg-contract-locked-requires = You need to be carrying {$items}.
wg-contract-locked-crew = Needs a crew of {$needed} in the sector, and yours has {$size}. Form a crew in Crew Setup.
wg-contract-locked-company = {$contractor} only hires its own people.
wg-contract-locked-hostile = {$contractor} won't deal with you while your standing with it is Hostile.
wg-contract-locked-first-look = {$rank} and above see new work from {$contractor} first. It opens to everyone else shortly.
wg-contract-locked-held = A favour holds this offer for {$name} for a few minutes more.
wg-contract-locked-no-site = All suitable sites are occupied. This offer will stay up until a site is free.
wg-contract-error-gone = Someone else signed that contract first.
wg-contract-error-no-board = No board that posts this contract is in the sector to hand out its cargo.
wg-contract-error-deposit = Your account can't cover the deposit of {$deposit} {$deposit ->
        [one] thaler
       *[other] thalers
    }.
wg-contract-error-start = The contract couldn't be started. Your deposit was returned.
wg-contract-error-no-site = Couldn't reserve a site. Your deposit has been refunded and the job is still available.

## Messages to the holder

wg-contract-message-wrap = [color=#9fd3e0][bold]Contracts:[/bold] {$message}[/color]
wg-contract-accepted = You signed the contract "{$title}". You have {$deadline} minutes. Track it in the Contracts app on your PDA.
wg-contract-cargo-spot = The cargo is waiting at {$station}. Its coordinates are {$x}, {$y}.
wg-contract-cargo-spot-bearing = The cargo is waiting at {$station}, {$bearing}. Its coordinates are {$x}, {$y}.
wg-contract-abandoned = You abandoned "{$title}". Any deposit is forfeit.
wg-contract-completed = "{$title}" is done. {$pay} {$pay ->
        [one] thaler has
       *[other] thalers have
    } been paid to your account{$crew ->
        [1] .
       *[other] , as your share of the crew's pay.
    }{$cut ->
        [0] {""}
       *[other] {" "}Your company took {$cut}.
    }
wg-contract-completed-owed = "{$title}" is done. You are owed {$pay} {$pay ->
        [one] thaler
       *[other] thalers
    }. It will be paid when you next open a contracts board.
wg-contract-failed = "{$title}" failed: {$reason} Any deposit is forfeit.
wg-contract-void = "{$title}" was called off: {$reason} {$deposit ->
        [0] {""}
       *[other] Your deposit of {$deposit} {$deposit ->
            [one] thaler
           *[other] thalers
        } was returned.
    }
wg-contract-owed-paid = {$pay} {$pay ->
        [one] thaler owed from finished contracts was
       *[other] thalers owed from finished contracts were
    } paid to your account.
wg-contract-owed-cash = {$pay} {$pay ->
        [one] thaler owed to you from contracts and bounties was
       *[other] thalers owed to you from contracts and bounties were
    } handed to you in cash.
wg-contract-cash-held = {$pay} {$pay ->
        [one] thaler is
       *[other] thalers are
    } waiting for you in cash at any contracts board.
wg-contract-owed-items = The items you earned while you were away have been handed to you.
wg-contract-package-delivered = "{$title}": {$done} of {$count} delivered.
wg-contract-anomaly-surveyed = "{$title}": {$done} of {$count} anomalies surveyed.

wg-contract-reason-expired = the deadline passed.
wg-contract-reason-lost = the cargo was lost or destroyed.
wg-contract-reason-escaped = the target got away.
wg-contract-reason-target-gone = the target is gone.
wg-contract-reason-escort-lost = the ship you were escorting was lost.
wg-contract-reason-escort-surrendered = the ship you were escorting surrendered.
wg-contract-reason-anomaly-collapsed = an anomaly collapsed before it was surveyed.
wg-contract-reason-hull-lost = the hull was destroyed.


## Contract cargo

wg-contract-package-name = {$name} for {$destination}
wg-contract-crate-name = contract parcel #{$id} for {$destination}
wg-contract-crate-void-name = empty contract crate
wg-contract-wreck-name = Wreck (contract #{$id})
wg-contract-item-examine = [color=#9fd3e0]Contract #{$id}, "{$title}", held by {$holder}. Deliver to {$destination}.[/color]
wg-contract-item-examine-site = [color=#9fd3e0]Contract #{$id}, "{$title}", held by {$holder}. Set down at {$site} on {$world}.[/color]
wg-contract-crate-line = {$done ->
    [true] [color=#7fd18b]{$name}: {$have}/{$count}[/color]
   *[false] {$name}: {$have}/{$count}
}
wg-contract-crate-missing-line = {$count} {$name}
wg-contract-crate-short = The manifest is short: {$missing}.
wg-contract-parcel-took = Took {$count}. Still needed: {$missing}.
wg-contract-parcel-full = Took {$count}. The manifest is complete. Carry the parcel aboard the contractor's station.
wg-contract-parcel-nothing = Nothing here is on the manifest. Still needed: {$missing}.
wg-contract-parcel-hands-full = Your hands are full, so the contract parcel was set at your feet.
wg-contract-parcel-on-pad = Your contract parcel is waiting on the contract pad beside the board.

## Where to go, and what to do

wg-contract-location-courier = Pick up at {$origin} and deliver to {$destination} ({$km} km).
wg-contract-location-supply = Fill the manifest parcel by using goods on it, then bring it to {$destination} ({$km} km).
wg-contract-location-supply-outpost = Use each item on the manifest parcel to pack it. Drop it at the outpost or a cargo depot on {$world}.
wg-contract-location-supply-planet = Gather what grows on {$world}. Fill the manifest parcel by using goods on it.
wg-contract-location-bounty = {$active ->
    [true] Target last seen about {$km} km out from {$home}. It shows on the sector radar.
   *[false] Target reported about {$km} km out from {$home}. Exact position once you sign.
}
wg-contract-location-recovery = {$active ->
    [true] Wreck about {$km} km out from {$home}. Bring the find to {$destination}.
   *[false] Wreck reported about {$km} km out from {$home}. Exact position once you sign. Bring the find to {$destination}.
}

wg-contract-objective-courier = Deliver the cargo to {$destination} ({$done}/{$count})
wg-contract-objective-goods = {$active ->
    [true] Pack {$name} ({$have}/{$count})
   *[false] Pack {$count} {$name}
}
wg-contract-objective-crate = Bring the full parcel aboard {$destination}
wg-contract-objective-crate-planet = Set the full parcel down at a cargo depot or outpost on {$world}, or bring it aboard {$destination}
wg-contract-objective-bounty = Destroy {$target}
wg-contract-objective-recover = Recover the {$item} from the {$planet ->
    [true] site
   *[false] wreck
}
wg-contract-objective-recover-many = Bring all {$count} {$item}s from the {$planet ->
    [true] site
   *[false] wreck
} to {$destination} ({$done}/{$count})
wg-contract-objective-return = Bring the {$item} to {$destination}
wg-contract-location-survey = {$active ->
    [true] Derelict about {$km} km out from {$home}. Expect hostiles aboard.
   *[false] Derelict reported about {$km} km out from {$home}. Exact position once you sign.
}
wg-contract-location-tow = {$active ->
    [true] Derelict about {$km} km out from {$home}. Tow it to within {$range} m of {$home}.
   *[false] Derelict reported about {$km} km out from {$home}. Exact position once you sign.
}
wg-contract-objective-tow = {$gap ->
    [-1] Tow the derelict to within {$range} m of {$destination}
   *[other] Tow the derelict to within {$range} m of {$destination} ({$gap} m away)
}
wg-contract-objective-survey = Scan every anomaly {$planet ->
    [true] at the site
   *[false] aboard
} with an anomaly scanner ({$done}/{$count})
wg-contract-objective-escort-meet = Meet {$target} at the rendezvous
wg-contract-objective-escort = Escort {$target} to {$destination}
wg-contract-location-escort = {$active ->
    [true] Rendezvous about 1–2 km out from {$home}, then escort to {$destination} ({$km} km). The ship waits for you there.
   *[false] Rendezvous near {$home}, then escort to {$destination} ({$km} km). Exact position once you sign.
}

wg-contract-claimed-name = {$name} [claimed: {$claimant}]
# Waypoint names are cut at 24 characters.
wg-contract-marker-name = Contract #{$id}{$depth ->
        [surface] , surface
        [cavern] , cavern
       *[none] {""}
    }
wg-contract-briefing-depth = {$depth ->
        [cavern] The site is underground. The way down is the cavern gate.
       *[surface] The site is on the surface.
    }
wg-contract-row-holder = held by {$holder}
wg-contract-harms = -{$points} with {$contractor}
wg-contract-credits = {$amount} {$credit}
wg-contract-details-bonus = Bonus
wg-contract-details-holder = Held by
wg-contract-details-harms = Standing
wg-contract-employer = Working for {$contractor}, on behalf of {$employer}.
wg-contract-requires-rope = a coil of load-bearing rope or tow cable
wg-contract-requires-tether-installer = a tether installer
wg-contract-row-crew = crew of {$crew}+
wg-contract-crew-bonus = +{$percent}% for each crewmate past {$past}, up to {$most} more
wg-contract-share = {$pool} thalers for a crew of {$size}, {$each} each

wg-contract-goods-entry = {$count} {$name}

## Admin commands

cmd-contractpost-desc = Posts an offer on the contract board from a contract template.
cmd-contractpost-help = Usage: contractpost <wgContract id> [<player> <character|->]. With a player, the offer is kept for that character alone.
cmd-contractpost-hint = wgContract id
cmd-contractpost-invalid = Expected one wgContract prototype id.
cmd-contractpost-failed = Could not post {$template}: there is no board, its contractor's station is not in the round, or it has no valid destination.
cmd-contractpost-done = Posted #{$id} "{$title}" for {$reward} {$reward ->
        [one] thaler
       *[other] thalers
    }.
cmd-contractlist-desc = Lists every offer and live contract on the contract board.
cmd-contractlist-help = Usage: contractlist
cmd-contractlist-none = Nothing on the contract board.
cmd-contractlist-entry = #{$id} [{$status}] {$title}: {$reward} {$reward ->
        [one] thaler
       *[other] thalers
    }, held by {$holder}

## Guidebook

guide-entry-wg-contracts = Contracts

## The second set of objectives.

wg-contract-location-mail = Collect the parcels at the board and deliver each to the station on its label. The route covers about {$km} km with {$count} stops.
wg-contract-objective-mail = Deliver the parcel for {$destination}
wg-contract-location-sweep = {$active ->
    [true] {$count} points out from {$home}, up to about {$km} km. The next one is on your waypoints.
   *[false] {$count} points out from {$home}, up to about {$km} km. Positions once you sign.
}
wg-contract-objective-sweep-count = Log {$count} points in open space
wg-contract-objective-sweep = Log the point at {$x}, {$y}
wg-contract-location-derelict = {$active ->
    [true] Derelict about {$km} km out from {$home}.
   *[false] Derelict reported about {$km} km out from {$home}. Exact position once you sign.
}
wg-contract-location-deploy = {$active ->
    [true] {$count} points out from {$home}, up to about {$km} km. The next one is on your waypoints.
   *[false] {$count} points out from {$home}, up to about {$km} km. Collect the buoys at the board. Positions once you sign.
}
wg-contract-objective-deploy-count = Set {$count} {$item}s adrift in open space
wg-contract-objective-deploy = Set a buoy adrift within {$range} m of {$x}, {$y}
wg-contract-location-picket = {$active ->
    [true] Picket point about {$km} km out from {$home}.
   *[false] Picket point about {$km} km out from {$home}. Exact position once you sign.
}
wg-contract-objective-picket = Hold within {$range} m of the point ({$percent}%, {$minutes} min in all), or destroy the raiders
wg-contract-objective-clear = Destroy every {$planet ->
    [true] den at the site
   *[false] nest aboard
} ({$done}/{$count})
wg-contract-objective-repair-weld = Weld the beacon back together
wg-contract-objective-repair-cell = Fit a power cell
wg-contract-objective-download = Stay by the terminal until the download completes ({$percent}%, {$minutes} min in all)
wg-contract-objective-inspect = Find the suspect cargo crate and examine it up close

wg-contract-point-logged = "{$title}": {$done} of {$count} points logged.
wg-contract-buoy-set = "{$title}": {$done} of {$count} buoys set.
wg-contract-picket-started = "{$title}": you're in position. Hold the point for {$minutes} minutes. Raiders are inbound.
wg-contract-recovered-one = "{$title}": {$done} of {$count} brought in.
wg-contract-download-started = "{$title}": the download has started. Stay by the terminal. It stops if nobody is near.
wg-contract-follow-up = A new lead: "{$title}" is on the board for your crew alone for the next {$minutes} minutes.
wg-contract-inspect-verb = Inspect cargo
wg-contract-inspect-done = You check the crate against its manifest and log what is really inside.
wg-contract-reason-device-lost = the objective aboard the derelict was destroyed.

## Planetside contracts.

wg-contract-location-planet = {$active ->
    [true] {$site} on {$world}. Its signal shows from orbit. Land and find it.
   *[false] A site on {$world}. Exact site once you sign.
}
wg-contract-location-hunt = {$active ->
    [true] In the {$place}. It is marked on your ships.
   *[false] In the {$place}. Marked once you sign.
}
wg-contract-world-unknown = an unknown world
wg-contract-site-unknown = a site
wg-contract-objective-construct = Set every kit down on the site, where it unfolds ({$done}/{$count})
wg-contract-kit-unfolded = "{$title}": {$done} of {$count} kits set up.
wg-contract-kit-blocked = Something is in the way. The kit needs a clear tile to unfold.
wg-contract-kit-noresale = Contract property, sealed to its site. No buyer will touch it, and it can't be taken apart.
wg-contract-receiving-locked = This receiving crate is sealed for the station's own faction.

wg-contract-drop-pod-landed = "{$title}": a supply pod with your kits has landed by the site, at {$x}, {$y}.
wg-contract-beacon-stale = This beacon's contract is over. It powers down.
wg-contract-beacon-not-surface = The balloon needs open sky. Use it out on the surface of the find's world.
wg-contract-beacon-not-near = {$count ->
        [0] There is nothing left for this beacon to send up.
        [one] The find has to be here, within two metres, to go up.
       *[other] All {$count} finds have to be here, within two metres, to go up.
    }
wg-contract-extracted = "{$title}": the finds are on their way up. The contractor pays {$percent}% of the fee, and the rest covers the lift.
