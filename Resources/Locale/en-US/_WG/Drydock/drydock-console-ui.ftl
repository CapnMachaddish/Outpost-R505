drydock-ui-title = Drydock
drydock-ui-no-ship = No ship

drydock-ui-repairs = Repairs
drydock-ui-deploying = Deploying

drydock-ui-refits = Refits
drydock-ui-refit-maxed = Fully refitted
drydock-ui-refit-no-parts = No parts
drydock-ui-refit-busy = Drydock busy

drydock-ui-booking-title = Drydock services
drydock-ui-booked = Berth { $berth } is booked. Follow the green lights in and hold still.
drydock-ui-cancel-booking = Cancel booking
drydock-ui-power-none = Cranes have no power

drydock-ui-cranes-blocked = { $count } { $count ->
    [one] crane
   *[other] cranes
} blocked. Clear the arm lanes.
drydock-ui-no-cranes = No cranes linked. Link them with a multitool.

drydock-ui-plot = Berth plot
drydock-ui-status = Berth status
drydock-ui-berth = Berth
drydock-ui-booking = Booking
drydock-ui-vessel = Vessel
drydock-ui-count-tiles = Hull
drydock-ui-count-parts = Parts
drydock-ui-count-damage = Damage
drydock-ui-quote = Quote
drydock-ui-supplies = Supplies
drydock-ui-supplies-materials = Materials
drydock-ui-supplies-parts = Parts
drydock-ui-supplies-chemicals = Chemicals
drydock-ui-supply-count = ×{ $count }
drydock-ui-supply-volume = { $amount }u
drydock-ui-eta = Time left
drydock-ui-expires = Expires
drydock-ui-credits = { $price } thlr
drydock-ui-clock = { $minutes }:{ $seconds }
drydock-ui-berth-lights = Berth lights
drydock-ui-repair-key = Repair
drydock-ui-book-repair-key = Book repair
drydock-ui-owner = Owner
drydock-ui-owner-player = Player
drydock-ui-owner-company = Player Company
drydock-ui-owner-none = Nobody
drydock-ui-aboard = Last Aboard
drydock-ui-aboard-never = Nobody seen
drydock-ui-aboard-now = Just now
drydock-ui-aboard-minutes = { $minutes } min ago
drydock-ui-aboard-hours = { $hours } h { $minutes } min ago
drydock-ui-salvage = Salvage
drydock-ui-salvage-refused = Refused
drydock-ui-break-key = Break hull
drydock-ui-break-confirm = Confirm: break hull
drydock-ui-refit-key = Refit { $mark }
drydock-ui-book-refit-key = Book refit { $mark }
drydock-ui-refit-mark = to Mk { $mark }
drydock-ui-refit-cost = Cost
drydock-ui-refit-units = { $parts } fitted
drydock-gauge-progress = Work
drydock-gauge-power = Crane power

drydock-lamp-vessel = Vessel
drydock-lamp-cranes = Cranes
drydock-lamp-lanes = Lanes
drydock-lamp-power = Power
drydock-lamp-work = Work
drydock-lamp-lights = Lights
drydock-lamp-unavailable = No berth to report on.
drydock-lamp-vessel-in = A ship is in the berth.
drydock-lamp-vessel-none = The berth is empty.
drydock-lamp-vessel-booked = A berth is booked for your ship.
drydock-lamp-vessel-unbooked = No berth is booked.
drydock-lamp-cranes-linked = Cranes are linked to this console.
drydock-lamp-cranes-none = No cranes are linked. Link them with a multitool.
drydock-lamp-lanes-clear = Every crane's arm lane is clear.
drydock-lamp-lanes-some = Some crane arms are blocked. Only cranes with a clear path can work.
drydock-lamp-lanes-blocked = Every crane's arm lane is blocked.
drydock-lamp-power-good = The cranes have full power.
drydock-lamp-power-low = The cranes are short of power and work slower.
drydock-lamp-power-none = The cranes have stalled for lack of power.
drydock-lamp-work-idle = No work is running.
drydock-lamp-work-deploying = The cranes are swinging out over the ship.
drydock-lamp-work-active = The cranes are working on the ship.
drydock-lamp-lights-on = The berth's guide lights are on.
drydock-lamp-lights-off = The berth's guide lights are off.

drydock-plot-berth = Berth { $berth }
drydock-plot-meters = { $meters } m
drydock-plot-no-cranes = No cranes linked
drydock-plot-no-berth = No berth assigned
drydock-plot-awaiting = Awaiting vessel
drydock-plot-inbound = Proceed to berth { $berth }
drydock-plot-deploying = Cranes deploying
drydock-plot-working = Work in progress { $percent }%
drydock-plot-breaking = Breaking hull { $percent }%
drydock-plot-sound = Hull sound
drydock-plot-surveyed = Survey: { $count } { $count ->
    [one] item
   *[other] items
}

drydock-upgrade-thrusters = Thrusters
drydock-upgrade-gyroscopes = Gyroscopes
drydock-upgrade-power = Power systems
drydock-upgrade-landing-thrusters = Atmospheric thrusters
drydock-upgrade-landing-thrusters-mark = for atmosphere
drydock-upgrade-landing-thrusters-lamp = ATMO
drydock-upgrade-durasteel = Durasteel plating
drydock-upgrade-durasteel-mark = with durasteel
drydock-upgrade-durasteel-lamp = DURA

drydock-console-materials-none = none
drydock-console-material-amount = { $name } { $sheets }
drydock-console-part-amount = { $name } ×{ $count }
drydock-ui-clean-drift = Clean Drift ({$price} thlr)
drydock-ui-record-key = Record Current Fit
drydock-ui-record-hint = Repairs rebuild the ship as its record has it. This records the ship as it stands, with the parts you added. Each added part is covered for one rebuild. Press once for the price and again to pay it.
drydock-console-no-drift = No Drift has soaked into this hull.
drydock-console-drift-cleaned = Hull scrubbed clean of Drift for {$price} thlr.

## Ship modules
drydock-ui-modules = Ship modules
drydock-ui-modules-empty = EMPTY
drydock-ui-modules-slot = SLOT { $slot }
    { $module }
drydock-ui-modules-drawer = Module bay
drydock-ui-modules-drawer-slot = FIT SLOT { $slot }
drydock-ui-modules-close = Close
drydock-ui-modules-remove = Empty slot (free)
drydock-ui-modules-fit = Fit to slot { $slot }
drydock-ui-modules-book = Book fitting to slot { $slot }
drydock-ui-modules-fitted = Fitted
drydock-ui-modules-fitted-elsewhere = Fitted in slot { $slot }
drydock-ui-modules-free = Free to fit.
drydock-ui-modules-kit-needed = Needs research: { $technology }. Bring a { $kit } aboard to fit it.
drydock-ui-modules-kit-aboard = Research: { $technology }. A { $kit } is aboard.
drydock-ui-modules-slot-taken = Empty slot { $slot } first
drydock-ui-repair-estimate = Repair estimate
drydock-ui-refit-estimate = Refit estimate
