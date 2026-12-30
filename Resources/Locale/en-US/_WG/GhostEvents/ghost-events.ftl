# The live events ghosts see: a title in Title Case, and one short line under it.

wg-live-event-unknown-ship = an unidentified ship

wg-live-event-ship-fight = Ship Fight
wg-live-event-ship-fight-detail = { $more ->
    [0] { $ship } against { $other }
   *[other] { $ship } against { $other } and { $more } more
}
wg-live-event-ship-under-fire = Ship Under Fire
wg-live-event-ship-under-fire-detail = { $more ->
    [0] { $ship }, fired on by { $other }
   *[other] { $ship }, fired on by { $other } and { $more } more
}
wg-live-event-stronghold = Stronghold Assault

wg-live-event-combat = Close Combat
wg-live-event-combat-detail = { $count } fighting
wg-live-event-combat-detail-place = { $count } fighting at { $place }

wg-live-event-boarding = Boarding Action
wg-live-event-boarding-detail-players = { $ship }, { $count ->
    [one] 1 boarder aboard
   *[other] { $count } boarders aboard
}
wg-live-event-boarding-detail-raid = { $ship }, raided by { $other }
wg-live-event-boarding-detail-hack = { $ship }, helm hacked by { $other }

wg-live-event-last-alive = Last One Alive
wg-live-event-last-alive-detail = { $ship }, { $count } dead aboard

wg-live-event-operation = On the Operating Table
wg-live-event-operation-detail-critical = { $name }, in critical condition
wg-live-event-operation-detail-dead = { $name }, no signs of life

wg-live-event-anomaly = Anomaly
wg-live-event-anomaly-detail = { $name }, { $percent }% of the way to supercritical
wg-live-event-anomaly-detail-supercritical = { $name }, going supercritical

wg-live-event-reactor = Reactor Overheating
wg-live-event-reactor-detail = { $place }, core at { $temperature } K
wg-live-event-meltdown = Reactor Meltdown

wg-live-event-breach = Losing Air
wg-live-event-breach-detail = { $ship }, { $count } aboard

wg-live-event-sand-maw = Sand Maw Attack
wg-live-event-sand-maw-detail = { $count ->
    [one] It has hold of { $name }
   *[other] It has hold of { $count } people
}

wg-live-event-crash = Ship Crash
wg-live-event-crash-detail = { $ship }, at { $speed } m/s
wg-live-event-crash-detail-ships = { $ship } and { $other }, at { $speed } m/s

wg-live-event-shipbreaking = Shipbreaking
wg-live-event-shipbreaking-detail = { $ship }, { $percent }% taken apart

wg-live-event-site = Active Site
wg-live-event-station = Busy Station
wg-live-event-place-detail = { $place }, { $count ->
    [one] 1 person there
   *[other] { $count } people there
}

wg-live-event-gathering = Gathering
wg-live-event-gathering-detail = { $count } people together
wg-live-event-gathering-detail-place = { $count } people together at { $place }
