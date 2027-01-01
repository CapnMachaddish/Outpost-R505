# The list of a machine person's last repairs.
wg-ipc-service-list-verb = Service Record
wg-ipc-service-list-verb-desc = The last repairs these machine parts had, and who did them.
wg-ipc-service-list-title = [bold]Service Record[/bold]
wg-ipc-service-list-empty = No repairs this shift.
wg-ipc-service-entry = { $time } { $what }, by { $by }
wg-ipc-service-entry-self = itself
wg-ipc-service-entry-mended = Mended { $subject }
wg-ipc-service-entry-treated = Used { $subject }
wg-ipc-service-entry-refitted = Refitted { $subject }
wg-ipc-service-entry-installed = Installed { $subject }
wg-ipc-service-entry-service = Full service

# A full service, and the tag it leaves.
wg-ipc-service-verb = Give a Full Service
wg-ipc-service-verb-desc = Ask to go over all their machine parts. It takes 90 seconds, 5 cable and some welding fuel, and leaves a tag with your name.
wg-ipc-service-alert-name = Full Service
wg-ipc-service-alert-desc = A mechanic offers you a full service. Click to accept, then stand still for 90 seconds with your chest open, or your face uncovered if your body is flesh. The tag it leaves makes overclocking heat a chassis more slowly, and lets a body of flesh give readings more often.

wg-ipc-service-offer-user = You offer { THE($target) } a full service.
wg-ipc-service-offer-target = { CAPITALIZE(THE($user)) } offers you a full service. Click the icon to accept.
wg-ipc-service-asked = { CAPITALIZE(THE($target)) } has been asked already.
wg-ipc-service-start = { CAPITALIZE(THE($user)) } starts on your service. Stand still.
wg-ipc-service-done-user = You finish the service and leave your tag on { THE($target) }.
wg-ipc-service-done-target = The service is done. Overclocking heats you more slowly while the tag is fresh.
wg-ipc-service-done-visor = The service is done. You wait half as long between readings while the tag is fresh.

wg-ipc-service-refuse-self = Someone else has to do that.
wg-ipc-service-refuse-closed = The chest has to be open.
wg-ipc-service-refuse-covered = The face has to be uncovered.
wg-ipc-service-refuse-tool = You need a multitool in hand.
wg-ipc-service-refuse-far = You're too far away.
wg-ipc-service-refuse-supplies = You need { $cable } cable and a welder with { $fuel } fuel.

wg-ipc-service-tag-examine = A service tag on the chest reads: [color=#8fd694]{ $by }, { $time }[/color]. It's good for about { $minutes } more minutes.
wg-ipc-service-tag-lost = The hit knocks the service tag off your chest!
