drydock-console-no-ship = No ship is in the berth.
drydock-console-reserved = Berth { $berth } is reserved for the { $ship }.
drydock-console-busy = The drydock is busy.
drydock-console-own-grid = The cranes can't work on the ship they're mounted on.
drydock-console-ship-moving = Hold the ship still first.
drydock-console-nothing-to-repair = Nothing to repair.
drydock-console-insufficient-funds = Insufficient funds: { $price } thlr required.
drydock-console-no-bank-account = No bank account found.
drydock-console-no-character = No character data found.
drydock-console-transaction-failed = The transaction failed.
drydock-console-started = Repair started: { $count } { $count ->
    [one] item
   *[other] items
} for { $price } thlr.
drydock-console-voucher-used = Repair started: { $count } { $count ->
    [one] item
   *[other] items
}, paid by your repair voucher.
drydock-console-refit-started = Refit started on { $count } { $count ->
    [one] machine
   *[other] machines
}.
drydock-console-unknown-refit = Unknown refit.
drydock-console-no-parts = No parts to refit.
drydock-console-refit-maxed = Fully refitted.
drydock-console-refit-tier-unavailable = That mark can't be fitted.
drydock-console-finished = Work complete on { $ship }.
drydock-console-finished-skipped = Work complete on { $ship }. Skipped { $count } { $count ->
    [one] item
   *[other] items
} the cranes couldn't do. Refunded: { $refund } thlr.
drydock-console-aborted = Ship left the berth. Unfinished work refunded: { $refund } thlr.
drydock-console-aborted-power = The cranes lost power. Unfinished work refunded: { $refund } thlr.
drydock-refund-waiting = Another { $amount } thlr will be refunded once the bank finishes a payment.
drydock-refund-lost = { $amount } thlr could not be refunded.
drydock-console-no-power = The cranes have no power.
drydock-console-cranes-blocked = The cranes' arms are blocked.
drydock-console-crane-busy = This crane is already working for another console.

drydock-console-insufficient-materials = Not enough materials: { $missing } short.
drydock-console-started-materials = Work started: { $count } { $count ->
    [one] item
   *[other] items
}, paid from stored materials.
drydock-console-finished-skipped-materials = Work complete on { $ship }. Skipped { $count } { $count ->
    [one] item
   *[other] items
} the cranes couldn't do. Materials returned: { $refund }.
drydock-console-aborted-materials = Ship left the berth. Unfinished work's materials returned: { $refund }.
drydock-console-aborted-power-materials = The cranes lost power. Unfinished work's materials returned: { $refund }.

drydock-berth-lights-no-berth = No berth to light up.

drydock-console-break-unavailable = This console can't break hulls.
drydock-console-break-station = Stations and outposts can't be broken.
drydock-console-break-indestructible = This hull is too tough for the cranes to break.
drydock-console-break-event = Bluespace event grids and the pieces broken off them can't be broken up.
drydock-console-break-own-faction = This hull flies for your faction. Only another faction can break it.
drydock-console-break-own-voucher = You got this hull with a voucher, so you can't break it.
drydock-console-nothing-to-break = Nothing to break.
drydock-console-break-started = Breaking up { $ship }: { $count } { $count ->
    [one] tile
   *[other] tiles
}.
drydock-console-break-finished = { $ship } is broken up. Recovered: { $yield }.
drydock-console-break-finished-skipped = Finished breaking { $ship }. { $count } { $count ->
    [one] tile
   *[other] tiles
} left standing. Recovered: { $yield }.
drydock-console-break-aborted = Ship left the berth. Breaking stopped. Recovered: { $yield }.
drydock-console-break-aborted-power = The cranes lost power. Breaking stopped. Recovered: { $yield }.

drydock-salvaged-flatpack-name = salvaged { $name } flatpack
drydock-salvaged-flatpack-description = { CAPITALIZE(INDEFINITE($name)) } { $name } stripped off a broken hull. It unpacks damaged.
drydock-voucher-examine-ship = Issued to the [color=yellow]{ $ship }[/color]. It repairs that ship only.
drydock-voucher-issued-popup = FREE REPAIR EARNED!
drydock-voucher-issued-holder = [font size=16][bold]FREE REPAIR EARNED![/bold][/font] The { $ship } gets one full repair at the Anvilhold Drydock, on the house. The voucher is in your hands: keep it on you when the cranes start.
drydock-voucher-issued-crew = [font size=16][bold]FREE REPAIR EARNED![/bold][/font] The { $ship } gets one full repair at the Anvilhold Drydock, on the house. { $holder } holds the voucher.

drydock-module-already-fitted = That module is already in this slot.
drydock-module-fitted-elsewhere = That module is already fitted in slot { $slot }; a ship carries one of each.
drydock-module-family = Slot { $slot } already holds a { wg-ship-module-family }; a ship carries one.
drydock-module-slot-taken = Slot { $slot } already holds a module; empty it first.
drydock-module-needs-kit = That module needs a { $kit } aboard the ship.
drydock-module-not-owner = Only the ship's deed holder can empty its module slots.
drydock-module-removed = Removed { $module } from slot { $slot }.

drydock-record-no-record = This ship has no repair record to change.
drydock-record-not-owner = Only the ship's owner can change its repair record. Carry the ship's deed.
drydock-record-damaged = Repair the ship first. Only an undamaged ship can be recorded.
drydock-record-tube-out = Retract the ship's docking umbilical first.
drydock-record-unchanged = The ship already matches its repair record.
drydock-record-only-uncovered = Nothing to record. These can't be covered: { $parts }.
drydock-record-offer = Recording the ship's current fit costs { $price } thlr. Press again within { $seconds } seconds to pay.
drydock-record-done = Current fit recorded for { $price } thlr.
drydock-record-added = Added, each covered for one rebuild: { $parts }.
drydock-record-tiles = { $count ->
    [one] Added { $count } hull tile.
   *[other] Added { $count } hull tiles.
}
drydock-record-moved = { $count ->
    [one] Moved or turned: { $count } part.
   *[other] Moved or turned: { $count } parts.
}
drydock-record-dropped = { $count ->
    [one] Taken off the record: { $count } part no longer aboard.
   *[other] Taken off the record: { $count } parts no longer aboard.
}
drydock-record-uncovered = Can't be covered: { $parts }.
drydock-record-part = { $count }x { $name }
drydock-record-more = { $count } more
