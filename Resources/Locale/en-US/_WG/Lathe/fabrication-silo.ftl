fabrication-silo-title = Fabrication silo
fabrication-silo-parts = Parts silo
fabrication-silo-chemicals = Chemical silo
fabrication-silo-machines = Supply connections
fabrication-silo-components = Stored components
fabrication-silo-reagents = Stored chemicals ({NATURALFIXED($volume, 2)}/{NATURALFIXED($max, 2)}u)
fabrication-silo-search = Search stored supplies
fabrication-silo-parts-hint = Insert components by using them on the silo, or dump a bag of them into it; only parts a linkable machine uses go in. Identical parts share one inventory row. Select a machine below to link or unlink it.
fabrication-silo-chemicals-hint = Pour chemicals in with a beaker, jug or jerry can; only chemicals a linkable machine uses go in. Stored chemicals do not react, so they only come out one at a time: alt-click with a beaker to insert it, then withdraw into it below. Select a machine below to link or unlink it.

fabrication-silo-part-stock = {$name} ×{$count}
fabrication-silo-reagent-stock = {$reagent}: {NATURALFIXED($amount, 2)}u

fabrication-silo-part-rejected = This item is not a component used in a fabrication recipe.
fabrication-silo-full = The parts silo is full.
fabrication-silo-upgrade-capacity = Capacity
fabrication-silo-insertion-failed = The silo could not accept these contents.
fabrication-silo-dump-verb = Load components into {$silo}
fabrication-silo-parts-left = Items that are not fabrication components stay in the container.
fabrication-silo-reagents-refused = The silo does not accept {$reagents}.
fabrication-silo-fill-partial = You transfer {$amount}u; the rest stays behind because the silo does not accept {$reagents}.

fabrication-silo-no-machines = No machines available. Machines must be on the same grid, within {$range} metres, and not linked to another silo of this type.
fabrication-silo-eject = Eject
fabrication-silo-eject-hint = Eject one stored item or physical stack from this group.
fabrication-silo-empty = No matching supplies stored.

fabrication-silo-container = Container: {$name} ({NATURALFIXED($volume, 2)}/{NATURALFIXED($max, 2)}u)
fabrication-silo-no-container-inserted = No container inserted.
fabrication-silo-insert = Insert
fabrication-silo-insert-hint = Insert the beaker or jug in your hand.
fabrication-silo-eject-container-hint = Eject the container into your hand.
fabrication-silo-withdraw-amount = {$amount}u
fabrication-silo-withdraw-all = All
fabrication-silo-withdraw-hint = Move this chemical, and only this chemical, into the inserted container.
fabrication-silo-withdraw-blocked = Insert a container with free space to withdraw.
fabrication-silo-discard = Discard
fabrication-silo-discard-hint = Delete all of this chemical from the silo. Click again to confirm.

signal-port-name-automation-slot-parts = Item: Parts
signal-port-description-automation-slot-parts = An automation slot for inserting fabrication parts into a parts silo.

fabrication-silo-no-container = Insert a beaker to withdraw into.
fabrication-silo-container-full = {CAPITALIZE(THE($container))} is full.
fabrication-silo-no-draw = Stored chemicals can only be withdrawn through the silo's console.
