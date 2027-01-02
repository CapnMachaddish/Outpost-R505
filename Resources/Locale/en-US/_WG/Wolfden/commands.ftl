cmd-wgden-desc = Show Wolfden's hub, build another, go there, stir or calm its stone, have something happen in a zone, and go to a landing zone.
cmd-wgden-help = Usage: { $command } <show | renew [form|any] [folk|any] [number] | tp | stir <cause> <strength> [minutes] | calm <cause> | event <event> [zone] | land <landing>>
cmd-wgden-invalid-args = Expected one of: show, renew [form|any] [folk|any] [number], tp, stir <cause> <strength> [minutes], calm <cause>, event <event> [zone], land <landing>.
cmd-wgden-hub = The hub is { $form }, { $folk }, number { $number } of season { $season }.
cmd-wgden-building = Being built: { $form }, { $folk }, number { $number }. Everybody moves over when it is done.
cmd-wgden-no-hub = There is no hub to go to.
cmd-wgden-refused = That can't be built now. Either one is being built already, that form has nothing to build it from yet, or wg.den.enabled or wg.shards.enabled is off.
cmd-wgden-cause = The stone stirs: { $cause }, strength { $strength }.
cmd-wgden-no-cause = The stone doesn't stir because of "{ $cause }".
cmd-wgden-calmed = The stone no longer stirs because of "{ $cause }".
cmd-wgden-hint-sub = <show|renew|tp|stir|calm|event|land>
cmd-wgden-hint-form = [form]
cmd-wgden-hint-folk = [folk]
cmd-wgden-hint-number = [number]
cmd-wgden-hint-cause = <cause>
cmd-wgden-hint-strength = <strength: 1 restless, 2 awake>
cmd-wgden-hint-minutes = [minutes]
cmd-wgden-no-event = There is no event { $event }.
cmd-wgden-event-refused = That can't happen there now. Somebody has to be in the zone, the event has to fit it, and a dangerous one can't be in the hub.
cmd-wgden-event-begins = { $event } begins in { $zone }.
cmd-wgden-event-asked = Everybody in { $zone } is asked whether they stay for: { $event }. It begins once they have answered, or after 30 seconds.
cmd-wgden-event-which = { $count ->
    [0] No zone begins with { $zone }.
   *[other] More than one zone begins with { $zone }. Type more of it.
}
cmd-wgden-hint-event = <event>
cmd-wgden-hint-zone = [zone, or the one you are in]
cmd-wgden-hint-landing = <landing>
cmd-wgden-no-landing = There is no landing zone { $landing }.
cmd-wgden-land-refused = That can't be done now. You need a body, and the server has to have room for another zone.
cmd-wgden-land-soon = You are taken there as soon as it is made.
