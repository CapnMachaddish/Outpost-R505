# Road sweeps: points along one stretch of a world's roads, reached in turn on foot or at the wheel.

wg-contract-location-road = {$active ->
    [true] {$count} checkpoints over about {$km} km on {$world}. Follow your waypoint to the next one.
   *[false] {$count} checkpoints over about {$km} km on {$world}. Accept to see the route.
}
wg-contract-objective-road-count = Reach all {$count} checkpoints in order, on foot or by vehicle
wg-contract-objective-road = Reach the road at {$x}, {$y}
wg-contract-road-ambush = "{$title}": movement off the road. It is an ambush.
wg-contract-road-cache = "{$title}": You found a supply cache by the road.

wg-contract-marshals-road-patrol = Road patrol
wg-contract-marshals-road-patrol-brief = Raiders have been stopping traffic on this road. Check in at all {$count} points along the route. Expect an ambush.
wg-contract-marshals-road-clearance = Highway clearance
wg-contract-marshals-road-clearance-brief = Wildlife has blocked the highway. Take a crew of at least two and check in at {$count} points along the road. Expect trouble at most stops.
wg-contract-coldev-road-survey = Road survey
wg-contract-coldev-road-survey-brief = We need a road survey before we can license any new outposts. Log all {$count} checkpoints in order. You can walk it, but a vehicle will save time.
