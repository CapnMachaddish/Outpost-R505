## The Favours tab: what contractors will do, for favours they owe, standing, or both.

wg-contract-tab-favours = Favours
wg-contract-favours-help = A contractor owes you a favour each time you reach a new rank with it, on every 4th job in a row, when you finish most stories and for low-paid jobs that say so. Favours pay for the bigger things on this tab. The rest costs standing or thalers. Standing can't be spent below neutral, and most things are once a shift.
wg-contract-favours-empty = No contractor has anything for you yet.
wg-contract-favours-usable-only = Only what I can use now
wg-contract-favours-fold-all = Collapse all
wg-contract-favours-open-all = Expand all
wg-contract-favours-ready = {$open} of {$count} open
wg-contract-favours-hidden = {$count ->
    [one] 1 more is locked.
   *[other] {$count} more are locked.
}
wg-contract-favours-standing = {$rank} · {$points} standing
wg-contract-callin-cost-favours = {$count ->
    [one] 1 favour
   *[other] {$count} favours
}
wg-contract-callin-cost-standing = {$points} standing
wg-contract-callin-cost-thalers = {$pay} thalers
wg-contract-callin-per-shift = {$count ->
    [one] Once a shift
   *[other] {$count} a shift
}{$used ->
    [0] {""}
   *[other] , {$used} used
}
wg-contract-callin-needs = Needs {$rank}
wg-contract-callin-button = Call it in
wg-contract-callin-button-confirm = Press again to confirm
wg-contract-standing-word-button = Vouch for me

wg-contract-callin-locked-rank = You need to be {$rank} or higher with them.
wg-contract-callin-locked-used = {$count ->
    [one] Already used this shift.
   *[other] Already used {$count} times this shift.
}
wg-contract-callin-locked-favours = {$count ->
    [one] They need to owe you a favour first.
   *[other] They need to owe you {$count} favours first.
}
wg-contract-callin-locked-standing = Costs {$points} standing, more than you have above neutral.
wg-contract-callin-locked-sees-hidden = You can already see the hidden markets.
wg-contract-callin-locked-thalers = Costs {$pay} thalers, more than your account holds.
wg-contract-callin-locked-story = Unlocks when you finish {$story}.
wg-contract-callin-no-account = You have no account to pay it into.
wg-contract-callin-done = {$contractor}: {$name}.
wg-contract-callin-not-on-world = A supply drop can only land on a world. Call it in while you're on the surface.
wg-contract-callin-no-room = There's no clear ground nearby for the pod to land on.
wg-contract-callin-pod-landing = The pod is landing close to you, at {$x}, {$y}.
wg-contract-callin-no-work = They have no other work to post right now.
wg-contract-callin-posted = "{$title}" is up on the board, held for you for {$minutes} minutes.
wg-contract-callin-no-live = You have no live contract with them that hasn't already had a raise.
wg-contract-callin-raised = "{$title}" now pays {$percent}% more.
wg-contract-callin-hidden-market-granted = The hidden markets now show in your Market app's Underground tab {$minutes ->
    [0] until the shift ends.
   *[other] for {$minutes} minutes.
}
wg-contract-callin-commend-radio = {$contractor} commends {$name} for good work on its behalf.
wg-contract-ledger-call-in = Called in: {$name}

wg-contract-loan-name = {$name} (on loan)
wg-contract-loan-examine = On loan. It's due back in {$minutes ->
    [one] a minute
   *[other] {$minutes} minutes
}.

## What contractors will do

wg-contract-callin-chit = Shop chit
wg-contract-callin-chit-desc = 20% off one purchase at their station's vending machines or traders' counters, up to 7,500 thalers off. Anyone can use it, so you can give it away or sell it.
wg-contract-callin-first-pick = First pick
wg-contract-callin-first-pick-desc = They post a new job straight away and hold it for you for 10 minutes.
wg-contract-callin-tow-gear = Tow gear
wg-contract-callin-tow-gear-desc = 30 m of tow cable and a tether installer, both to keep.
wg-contract-callin-advance = Pay advance
wg-contract-callin-advance-desc = 30,000 thalers paid into your account now.
wg-contract-callin-jetpack = Jetpack loan
wg-contract-callin-jetpack-desc = A filled jetpack on loan for 30 minutes.
wg-contract-callin-danger-money = Danger money
wg-contract-callin-danger-money-desc = 20% more pay on one contract you're running for them.
wg-contract-callin-commend = Commendation
wg-contract-callin-commend-desc = They commend you by name on the cargo channel.
wg-contract-callin-drill = Mining drill loan
wg-contract-callin-drill-desc = A mining drill on loan for 45 minutes.
wg-contract-callin-voucher = Drydock voucher
wg-contract-callin-voucher-desc = Pays for one full repair of any ship at the Anvilhold Drydock.
wg-contract-callin-meal = Rations and a medkit
wg-contract-callin-meal-desc = A box of rations and a first aid kit.
wg-contract-callin-pod = Supply drop
wg-contract-callin-pod-desc = A pod with rations, medkits and a spare air tank, dropped close to you. Only works on a world's surface.
wg-contract-callin-rations = Ration crate
wg-contract-callin-rations-desc = A full crate of field rations, delivered where you're standing.
wg-contract-callin-scanner = Anomaly scanner loan
wg-contract-callin-scanner-desc = An anomaly scanner on loan for 45 minutes.
wg-contract-callin-scrip-tsf = Military credits
wg-contract-callin-scrip-tsf-desc = 3 UN military credits to spend at the requisition station.
wg-contract-callin-scrip-pdv = Data chits
wg-contract-callin-scrip-pdv-desc = 3 data chits to spend at the requisition station.
wg-contract-callin-scrip-asf = Reward grants
wg-contract-callin-scrip-asf-desc = 3 reward grants to spend at the grant kiosk.
wg-contract-callin-scrip-mmc = Industrial credits
wg-contract-callin-scrip-mmc-desc = 3 MMC industrial credits to spend at the requisition kiosk.
wg-contract-callin-stabiliser = Drift stabiliser loan
wg-contract-callin-stabiliser-desc = A Drift stabiliser flatpack on loan for 60 minutes. It's taken back when the time is up, even if you've built it.
wg-contract-callin-crate = Ship component crate
wg-contract-callin-crate-desc = One crate of ship components. Unlike most things here, it can be sold.
wg-contract-callin-hidden-market = Hidden market access
wg-contract-callin-hidden-market-desc = Shows Helios and the Underground's fence in your Market app's Underground tab for the rest of the shift, with their prices, wants and alerts.
wg-contract-callin-hidden-market-feed = Hidden market feed
wg-contract-callin-hidden-market-feed-desc = Sevastopol's feed on the hidden markets. Shows Helios and the Underground's fence in your Market app's Underground tab for the rest of the shift.

## Shops: chits and the contractor short of hands

wg-contract-price-chit = Shop chit
wg-contract-price-card = Loyalty card
wg-contract-price-and-card = {$rule}, and a loyalty card
wg-contract-price-short-handed = Thanks from {$contractor}
wg-contract-chit-spent = The {$chit} is spent.
wg-contract-chit-examine = {$percent}% off {$reusable ->
    [true] every purchase
   *[false] one purchase
} at {$station} ({$services}).
wg-contract-chit-examine-anywhere = {$percent ->
    [100] Covers up to {$max} thalers of {$services} anywhere.
   *[other] {$percent}% off {$services} anywhere, up to {$max} thalers off.
}
wg-contract-chit-replaces = It doesn't add to other discounts: you pay the lower of the two prices, and it's only spent if its price is the lower one.
wg-contract-chit-bound = It's made out to {$name} and only works for them.
wg-contract-chip-short-handed = Short-handed
wg-contract-short-handed-radio = {$contractor} is short-handed this shift. Finish a job for it and you get {$percent}% off at {$station} until the shift ends.
wg-contract-short-handed-note = {$contractor} is short-handed this shift. Finish a job for it and you get {$percent}% off at {$station} until the shift ends.
wg-contract-short-handed-thanks = {$contractor} thanks you: {$percent}% off at its station for the rest of the shift.

## The counter, and favours that call on other systems

wg-contract-callin-tow-kit = Tow kit
wg-contract-callin-tow-kit-desc = 30 m of tow cable and a tether installer, both to keep.
wg-contract-callin-recall = Recall beacon
wg-contract-callin-recall-desc = Use it in your hand and keep hold of it. After 15 seconds it takes you to their station. Single use.
wg-contract-callin-deposit-voucher = Deposit box voucher
wg-contract-callin-deposit-voucher-desc = Up to 1,000,000 thalers off one safety deposit box at any station that rents them. It takes the place of a standing discount and doesn't add to it.
wg-contract-callin-tug = Luggage tug loan
wg-contract-callin-tug-desc = A tug and 2 trolleys on loan for 60 minutes, for moving crates around a station.
wg-contract-callin-maintenance-pass = Maintenance pass
wg-contract-callin-maintenance-pass-desc = Opens the station's maintenance doors while you hold it. On loan for 2 hours.
wg-contract-callin-jetpack-buy = Jetpack
wg-contract-callin-jetpack-buy-desc = A filled jetpack to keep.
wg-contract-callin-warrants = Warrant intel
wg-contract-callin-warrants-desc = Marks every open warrant on your current world on radar and tells you where each target is.
wg-contract-callin-drill-buy = Mining drill
wg-contract-callin-drill-buy-desc = A mining drill to keep.
wg-contract-callin-drydock-note = Drydock credit note
wg-contract-callin-drydock-note-desc = Covers up to 15,000 thalers of drift cleaning, repairs or refits at any drydock that takes thalers.
wg-contract-callin-market-tip = Market tip
wg-contract-callin-market-tip-desc = Tells you which 3 goods are selling furthest above their usual price right now, and where.
wg-contract-callin-exchange-tsf = Exchange for military credits
wg-contract-callin-exchange-tsf-desc = Trade 5 of any other faction's scrip from your hand for 3 UN military credits.
wg-contract-callin-exchange-pdv = Exchange for data chits
wg-contract-callin-exchange-pdv-desc = Trade 5 of any other faction's scrip from your hand for 3 data chits.
wg-contract-callin-exchange-asf = Exchange for reward grants
wg-contract-callin-exchange-asf-desc = Trade 5 of any other faction's scrip from your hand for 3 reward grants.
wg-contract-callin-exchange-mmc = Exchange for industrial credits
wg-contract-callin-exchange-mmc-desc = Trade 5 of any other faction's scrip from your hand for 3 MMC industrial credits.
wg-contract-callin-medkit-buy = First aid kit
wg-contract-callin-medkit-buy-desc = A full first aid kit.
wg-contract-callin-rations-buy = Ration crate
wg-contract-callin-rations-buy-desc = A full crate of field rations, delivered where you're standing.
wg-contract-callin-combat-medkit-buy = Combat medkit
wg-contract-callin-combat-medkit-buy-desc = A full combat medkit.
wg-contract-callin-fuel-note = Counter credit note
wg-contract-callin-fuel-note-desc = Covers up to 5,000 thalers at any trader's counter, refuelling included.
wg-contract-callin-licence = Import licence
wg-contract-callin-licence-desc = Lets you buy 3 more crates of capped luxury goods from each station's vendors for the rest of the shift.
wg-contract-callin-scanner-buy = Anomaly scanner
wg-contract-callin-scanner-buy-desc = An anomaly scanner to keep.
wg-contract-callin-escort = Escort wing
wg-contract-callin-escort-desc = Two of their armed ships escort yours for 20 minutes. They only fire on ADS and Reaver ships. Call it in from aboard a ship in open space.
wg-contract-callin-relay-buy = Relay anchor
wg-contract-callin-relay-buy-desc = A relay anchor flatpack to build and keep.
wg-contract-callin-vehicle = Vehicle loan
wg-contract-callin-vehicle-desc = A drop beacon for an ATV, on loan for 60 minutes. Use it outdoors on open ground.
wg-contract-callin-quiet-exit = Recall beacon
wg-contract-callin-quiet-exit-desc = Takes you to the Vipers' office at Camelot. Use it in your hand and keep hold of it for 15 seconds. Single use.
wg-contract-callin-loyalty-card = Loyalty card
wg-contract-callin-loyalty-card-desc = 10% off every purchase at their station's shops, on top of any other discount. It's made out to you and only works for you.
wg-contract-callin-commendation-ribbon = Commendation ribbon
wg-contract-callin-commendation-ribbon-desc = A ribbon for long service with them, worn at the neck.
wg-contract-callin-item-loyalty-card = {$contractor} loyalty card
wg-contract-callin-item-ribbon = {$contractor} commendation ribbon
wg-contract-callin-item-ribbon-desc = Awarded by {$contractor} for long service.

wg-contract-callin-exchange-none = Hold at least {$count} of another faction's scrip in your hand.
wg-contract-callin-escort-no-ship = An escort wing can only meet a ship in open space. Call it in from aboard one.
wg-contract-callin-escort-coming = An escort wing is on its way to {$ship}.
wg-contract-callin-tip-none = Nothing is selling above its usual price right now.
wg-contract-callin-tip = Best prices right now:
wg-contract-callin-tip-line = {$good}: {$pay} thalers at {$station}.
wg-contract-callin-licence-granted = You can buy {$count} more crates of capped goods from each station's vendors until the shift ends.
wg-contract-callin-warrants-no-world = Warrant intel only covers the world you're on. Call it in from one.
wg-contract-callin-warrants-none = There are no open warrants on this world.
wg-contract-callin-warrants-found = {$count ->
    [one] One open warrant on this world, now marked on radar:
   *[other] {$count} open warrants on this world, now marked on radar:
}
wg-contract-callin-warrants-line = {$name}, near {$x}, {$y}.

wg-contract-recall-armed = The beacon is counting down from {$seconds} seconds. Keep hold of it.
wg-contract-recall-cancelled = You cancel the beacon.
wg-contract-recall-nowhere = The beacon can't find a station to take you to.
wg-contract-recall-contained = The beacon can't pull you out of there.
wg-contract-recall-done = The beacon brings you to {$station}.
wg-contract-hull-locked = You need to be {$rank} or higher with {$contractor} to buy this hull.

wg-contract-newcomer-pay = Your first contract this shift pays {$percent}% more: {$pay} thalers on top.
wg-contract-retainer = {$contractor} pays you its retainer for the shift: {$pay} thalers.
wg-contract-buy-back = {$contractor} pays {$percent}% over the usual rate for your goods: {$pay} thalers on top, into your bank account.
wg-contract-buy-back-owed = {$contractor} pays {$percent}% over the usual rate for your goods: the {$pay} thalers on top are owed to you. Opening a contracts board tries the payment again.
wg-contract-price-sale-day = Sale day at {$station}
wg-contract-chip-sale-day = Sale day
wg-contract-sale-day-radio = Sale day at {$station}: {$percent}% off every vending machine aboard until the shift ends.
wg-contract-sale-day-note = It's sale day at {$station}: {$percent}% off every vending machine aboard until the shift ends.

wg-contract-location-pests = Loose aboard {$station}. No ship needed.
wg-contract-objective-pests = {$active ->
    [true] Kill the vermin ({$done}/{$count})
   *[false] Kill {$count} vermin
}

wg-encounter-name-favour-escort-tsf = UN escort wing {$designation}
wg-encounter-name-favour-escort-pdv = Vanguard escort wing {$designation}
wg-encounter-name-ferry = Port Authority ferry {$designation}
wg-encounter-announce-ferry = This is {$name}, the Port Authority ferry, calling at {$stops} stations, first {$destination}. Passengers can board or leave while we're docked. The ride is free.
wg-contract-callin-loaner = Loaner shuttle
wg-contract-callin-loaner-desc = A Port Authority Guppy, docked at the station you're on and lent for 90 minutes. It flies itself back once the time is up and nobody is aboard.
wg-contract-callin-loaner-none = There's nowhere here to dock a loaner. Call it in from aboard a station.
wg-contract-callin-loaner-docked = {$ship} is docked at {$station} and yours for {$minutes} minutes.
wg-contract-callin-loaner-adrift = {$station} had no free dock, so {$ship} is waiting nearby. It's yours for {$minutes} minutes.
wg-contract-callin-loaner-due = {$ship} is due back. Get off and it flies home on its own.
wg-contract-callin-loaner-gone = {$ship} has gone back to the Port Authority.
wg-contract-callin-loaner-taken = {$ship} is overdue and has gone back to the Port Authority. You were dropped off at the station it was lent from.
