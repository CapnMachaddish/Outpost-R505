cmd-wgshard-desc = List zones, make, store, wake and delete them, and measure what a trip to disk costs.
cmd-wgshard-help = Usage: { $command } <list | make <kind> [seed] | store <id> | wake <id> | blink <id> | tp <id> | trips <id> <count> | delete <id>>
cmd-wgshard-disabled = This server runs no zones. Set wg.shards.enabled to true.
cmd-wgshard-invalid-args = Expected one of: list, make <kind> [seed], store <id>, wake <id>, blink <id>, tp <id>, trips <id> <count>, delete <id>.
cmd-wgshard-empty = There are no zones.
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
cmd-wgshard-hint-sub = <list|make|store|wake|blink|tp|trips|delete>
cmd-wgshard-hint-kind = <kind>
cmd-wgshard-hint-seed = [seed]
cmd-wgshard-hint-id = <id>
cmd-wgshard-hint-trips = <count>
