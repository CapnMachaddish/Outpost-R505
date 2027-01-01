cmd-wgshard-desc = List zones, make, store, wake, delete and rewind them, and measure what a trip to disk costs.
cmd-wgshard-help = Usage: { $command } <list | make <kind> [seed] | store <id> | wake <id> | blink <id> | tp <id> | trips <id> <count> | delete <id> | files <id> | rewind <id> <file> | load | strain <ms> [minutes]>
cmd-wgshard-disabled = This server runs no zones. Set wg.shards.enabled to true.
cmd-wgshard-invalid-args = Expected one of: list, make <kind> [seed], store <id>, wake <id>, blink <id>, tp <id>, trips <id> <count>, delete <id>, files <id>, rewind <id> <file>, load, strain <ms> [minutes].
cmd-wgshard-empty = There are no zones.
cmd-wgshard-unlisted = The list of zones has not been read from the database yet.
cmd-wgshard-file = { $file }
cmd-wgshard-file-counts = { $file } (in use)
cmd-wgshard-rewound = Zone { $id } goes back to { $file }. Whatever has left the zone since then now exists twice.
cmd-wgshard-rewind-refused = Zone { $id } is { $state }. Only a zone that is Stored can go back, and only to a file that wgshard files lists; { $file } may not be one.
cmd-wgshard-row = { $id } | { $kind } | { $state } | things: { $things } | files: { $files } | last fault: { $fault }
cmd-wgshard-row-none = none
cmd-wgshard-unknown = { $count ->
    [0] No zone's id starts with "{ $id }".
    *[other] More than one zone's id starts with "{ $id }".
}
cmd-wgshard-unknown-kind = There is no kind of zone called "{ $kind }".
cmd-wgshard-made = Making zone { $id } of kind { $kind } from seed { $seed }.
cmd-wgshard-done = Zone { $id } is now { $state }.
cmd-wgshard-refused = Zone { $id } can't do that now. It is { $state }, or somebody is in it.
cmd-wgshard-trips-started = Zone { $id } makes { $trips } trips to disk and back.
cmd-wgshard-trip = Trip { $trip }, { $phase }: { $cost }
cmd-wgshard-strained = Every tick takes { $ms } ms longer for { $minutes } minutes.
cmd-wgshard-load = Held back: { $step }. By itself: { $own }; asked for by the panel: { $asked }. Work in a tick: { $ms } ms, { $strain } of them made up. Free memory: { $free } GB.
cmd-wgshard-hint-sub = <list|make|store|wake|blink|tp|trips|delete|files|rewind|load|strain>
cmd-wgshard-hint-ms = <ms of every tick>
cmd-wgshard-hint-minutes = [minutes]
cmd-wgshard-hint-kind = <kind>
cmd-wgshard-hint-seed = [seed]
cmd-wgshard-hint-id = <id>
cmd-wgshard-hint-file = <file>
cmd-wgshard-hint-trips = <count>
