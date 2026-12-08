# Road sweeps: points along one stretch of a world's roads, reached in turn on foot or at the wheel.

wg-contract-location-road = {$active ->
    [true] {$count} points along the roads of {$world}, about {$km} km of road end to end. The next one is on your waypoints.
   *[false] {$count} points along the roads of {$world}, about {$km} km of road. Positions on accepting.
}
wg-contract-objective-road-count = Reach {$count} points along the road, in turn, on foot or driving
wg-contract-objective-road = Reach the road at {$x}, {$y}
wg-contract-road-ambush = "{$title}": movement off the road. It's an ambush!
wg-contract-road-cache = "{$title}": someone stashed a cache by the road here. It's yours if you want it.

wg-contract-marshals-road-patrol = Road patrol
wg-contract-marshals-road-patrol-brief = Raiders have been stopping traffic on a world's roads. Drive the route and check in at {$count} points along it; a ground vehicle makes short work of the distance. Expect to be shot at.
wg-contract-marshals-road-clearance = Highway clearance
wg-contract-marshals-road-clearance-brief = Wildlife has taken over a stretch of road on one of the harsher worlds. Drive it end to end and check in at {$count} points; most of them will be a fight. Bring a crew of two or more.
wg-contract-coldev-road-survey = Road survey
wg-contract-coldev-road-survey-brief = Before it licenses more outposts, the office wants the state of a world's roads on record. Drive the route and log {$count} points along it. A ground vehicle is the quick way.
