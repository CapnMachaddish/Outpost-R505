wg-ship-module-key = { $label } { $charges }/{ $max }
wg-ship-module-key-toggle = { $label } { $on ->
    [true] ON
   *[false] OFF
}
wg-ship-module-tooltip = Fire with { $key } while piloting, or press this key.
wg-ship-module-status-ready = READY
wg-ship-module-status-cooldown = COOLDOWN
wg-ship-module-status-charging = CHARGING { $seconds }s
wg-ship-module-status-unpowered = HELM UNPOWERED
wg-ship-module-status-shields = SHIELDS ON
wg-ship-module-status-ftl = IN FTL
wg-ship-module-status-docked = DOCKED
wg-ship-module-status-anchored = ANCHORED
wg-ship-module-status-venting = VENTING
wg-ship-module-status-overloaded = OVERLOADED
wg-ship-module-status-held = HELD
wg-ship-module-status-planet = OVER PLANET
wg-ship-module-status-nofield = NO FIELD
wg-ship-module-status-burntout = BURNT OUT
wg-ship-module-status-active = ACTIVE { $seconds }s
wg-ship-module-status-engaged = ENGAGED
wg-ship-module-status-online = ONLINE
wg-ship-module-status-reserve = { $percent }%
wg-ship-module-status-empty = EMPTY

wg-ship-module-refused-unpowered = The helm has no power to fire it.
wg-ship-module-refused-shields = A shield generator is on. Switch it off and give the field a few seconds to clear.
wg-ship-module-refused-ftl = Not during a jump.
wg-ship-module-refused-docked = Not while docked.
wg-ship-module-refused-anchored = The hull is held fast.
wg-ship-module-refused-venting = Not while the ship vents its heat.
wg-ship-module-refused-overloaded = Not while the shield generator is overloaded.
wg-ship-module-refused-empty = No charge ready.
wg-ship-module-refused-held = Something has hold of the hull.
wg-ship-module-refused-planet = Not over a planet.
wg-ship-module-refused-nofield = Raise the ship's shield field first.
wg-ship-module-refused-burntout = The ship is burnt out. Wait for it to come back.
wg-ship-module-refused-passive = It is always on while fitted.
wg-ship-module-refused-running = It is already running.

wg-ship-module-jets-name = MJ-3 "Sidestep" Maneuvering Jets
wg-ship-module-jets-description = Kicks the ship whichever way the pilot steers. Three charges, one back every 8 s. Won't fire while a shield generator is on, except a deflector. Light hulls get the biggest push.
wg-ship-module-jets-label = JETS
wg-ship-module-jets-no-direction = Hold a direction to burn along.

wg-ship-module-skimmer-name = PS-2 "Wolf" Phase Skimmer
wg-ship-module-skimmer-description = Phases the ship out and drops it back up to 160 m along its course: the way it is moving, or the way the pilot steers if it is nearly still. Stops short of other hulls, shakes off missile locks and heats the hull a little. Heavy ships skim less. Three charges, one back every 10 s.
wg-ship-module-skimmer-label = SKIM
wg-ship-module-skimmer-blocked = No clear space to skim into.

wg-ship-module-gyros-name = GX-4 Advanced Gun Gyros
wg-ship-module-gyros-description = Every turning ship gun on the hull swings half as fast again. Always on.
wg-ship-module-gyros-label = GYROS

wg-ship-module-fortress-name = FS-9 "Bastille" Fortress Shield
wg-ship-module-fortress-description = Hardens the raised shield field: hits it absorbs heat the ship a quarter as much. While it is on the guns stay silent and the field builds hard heat every second, so it can overload you. Switch it on and off; it drops when the field does.
wg-ship-module-fortress-label = FORTRESS

wg-ship-module-feeder-name = AF-2 Accelerated Ammo Feeder
wg-ship-module-feeder-description = For 6 s every ballistic ship gun fires twice as fast, and heats the ship twice as fast too. Energy guns and missile launchers are left alone. One charge, back in 24 s.
wg-ship-module-feeder-label = FEEDER

wg-ship-module-radiator-name = RF-2 Radiator Fins
wg-ship-module-radiator-description = Soft heat, the kind your own guns make, cools 50% faster. The ship shows up from much further away on sensors. Always on. One soft heat sink per ship.
wg-ship-module-radiator-label = RADIATORS

wg-ship-module-flush-name = EF-1 Emergency Flush
wg-ship-module-flush-description = Dumps all of the ship's soft heat in 2 s with the shield still up. The guns can't fire for 4 s and the ship flares on sensors. Hard heat stays. One charge, back in 45 s. One soft heat sink per ship.
wg-ship-module-flush-label = FLUSH
wg-ship-module-flush-cold = There is next to no soft heat to flush.

wg-ship-module-exchanger-name = HX-6 Heat Exchanger
wg-ship-module-exchanger-description = Slowly turns hard heat, the kind that comes through the shield, into soft heat, even under fire. The ship is just as hot, but soft heat cools with the shield up. Stops while a fortress shield is on. Always on.
wg-ship-module-exchanger-label = EXCHANGER

wg-ship-module-redline-name = RR-0 Redline Reactor
wg-ship-module-redline-description = Guns fire twice as fast and hit 50% harder, thrust is up 75% and the ship flies faster. Guns and engines both heat the ship, and hot guns no longer hold their fire. Past 75% heat, guns and thrusters cut out at random. At 100% the reactor goes critical and the ship blows up 5 s later. Venting won't stop it. Near a station it shuts down instead and leaves the ship dead for 45 s. Missile launchers get nothing. One ill-advised module per ship.
wg-ship-module-redline-label = REDLINE
wg-ship-module-redline-warning = Reactor past its redline! Parts are cutting out.
wg-ship-module-redline-critical = REACTOR CRITICAL! { $seconds } s
wg-ship-module-redline-scram = The reactor shut itself down. The ship is dead for now.
wg-ship-module-redline-radar = REACTOR CRITICAL

wg-ship-module-last-name = LA-1 Last Argument
wg-ship-module-last-description = Every ship gun does triple damage for 5 s. Then the ship has no guns, shields or thrust for 25 s. Missile launchers get nothing. One charge, back in 90 s. One ill-advised module per ship.
wg-ship-module-last-label = LAST ARG

wg-ship-module-unshielded-name = UR-8 Unshielded Reactor
wg-ship-module-unshielded-description = The ship holds twice the heat and cools twice as fast. The largest generator irradiates everyone nearby, worse the hotter the ship runs. Always on. One ill-advised module per ship.
wg-ship-module-unshielded-label = UNSHIELDED

wg-ship-module-burnhull-name = BH-3 Hull Burner
wg-ship-module-burnhull-description = Heat never overloads the shield. Heat the ship can't hold melts its walls and starts fires aboard instead. Always on. One ill-advised module per ship.
wg-ship-module-burnhull-label = HULL BURN

wg-ship-module-armor-name = HA-5 Heavy Armor
wg-ship-module-armor-description = Walls, guns and thrusters take 25% less damage. Thrust and turning are down 15%. Always on.
wg-ship-module-armor-label = ARMOR

wg-ship-module-overrides-name = SO-7 Safety Overrides
wg-ship-module-overrides-description = 50% more thrust, 30% faster turning, a higher top speed and twice the cooling. Ship guns reach half as far and the ship can't vent. Missile launchers keep their range. Always on.
wg-ship-module-overrides-label = OVERRIDES

wg-ship-module-burndrive-name = BD-2 Burn Drive
wg-ship-module-burndrive-description = Drives the ship hard along its nose for 5 s. It barely turns while burning. Won't fire while a shield generator is on, except a deflector. Heavy ships get less of a push. One charge, back in 30 s.
wg-ship-module-burndrive-label = BURN

wg-ship-module-family = { $family ->
    [IllAdvised] ill-advised module
    [SoftSink] soft heat sink
   *[other] module of its kind
}

ui-options-function-wg-ship-module-first = Ship Module 1
ui-options-function-wg-ship-module-second = Ship Module 2
ui-options-function-wg-ship-module-third = Ship Module 3

cmd-shipmodule-desc = Fits a ship module into a slot of any ship, free and at once, or empties the slot.
cmd-shipmodule-help = Usage: { $command } <grid entity | here> <slot 1-3> <module id | none>
cmd-shipmodule-hint-slot = <slot 1-3>
cmd-shipmodule-hint-module = <module id | none>
cmd-shipmodule-unknown = "{ $module }" isn't a ship module.
cmd-shipmodule-fitted = Fitted { $module } into slot { $slot }.
cmd-shipmodule-fitted-elsewhere = { $module } is already fitted in slot { $slot }; a ship carries each module once.
cmd-shipmodule-family = Can't fit { $module }: slot { $slot } already holds a { wg-ship-module-family }, and a ship carries one.
cmd-shipmodule-emptied = Emptied slot { $slot }.
