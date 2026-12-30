cmd-inspect-desc = Opens the Inspector on an entity.
cmd-inspect-help = Usage: { $command } <entity number>

wg-inspector-verb = Inspect
wg-inspector-title = Inspector ({ $entity })
wg-inspector-name-line = { $name } ({ $prototype })
wg-inspector-player-panel = Player Panel
wg-inspector-engine = View Variables
wg-inspector-engine-tooltip = Opens the engine's own window on this entity.
wg-inspector-search = Search components, fields and values
wg-inspector-live = Live
wg-inspector-live-tooltip = Values refresh every second. What you are typing stays.
wg-inspector-different = Only Different
wg-inspector-different-tooltip = Shows only what differs from the entity's prototype.
wg-inspector-refresh = Refresh
wg-inspector-look-only = You can only look here. Changing anything needs the VarEdit flag.
wg-inspector-column-field = Field
wg-inspector-column-server = Server
wg-inspector-column-client = Client
wg-inspector-nothing = Nothing matches.
wg-inspector-none = None
wg-inspector-empty = empty
wg-inspector-engine-fields = Kept by the Engine ({ $count })
wg-inspector-engine-fields-tooltip = What every component has: when it was made and changed, and how far along it is.
# A popup stays 0.04 seconds for each letter: this one is about three.
wg-inspector-gone = There is no entity { $entity }. It was deleted, or the number never belonged to one.
wg-inspector-hidden = Hidden: a network address
wg-inspector-on = On
wg-inspector-off = Off
wg-inspector-entries-only =
    { $count ->
        [0] Empty
        [one] 1 entry
       *[other] { $count } entries
    }
wg-inspector-entries =
    { $count ->
        [one] 1 entry: { $entries }
       *[other] { $count } entries: { $entries }
    }

wg-inspector-origin-added = Added
wg-inspector-origin-missing = Removed
wg-inspector-origin-client = Client Only
wg-inspector-component-add = Add Component
wg-inspector-component-add-title = Add Component
wg-inspector-component-restore = Put Back
wg-inspector-component-remove = Remove
wg-inspector-component-missing = The prototype has this component, but it was removed from the entity.
wg-inspector-component-warning = { $component } came with the entity's prototype. Removing it can break the entity, and its values are lost.
wg-inspector-component-warning-added = Removing { $component } loses its values.

wg-inspector-name =
    { $path }
    Type: { $type }
wg-inspector-name-differs =
    { $path }
    Type: { $type }
    Prototype: { $original }
wg-inspector-client-none = The client has no value here, or can't read it.
wg-inspector-client-differs = { $value } (differs)
wg-inspector-pin = Pin on Top
wg-inspector-open = Show What Is Inside
wg-inspector-open-entity = Open in the Inspector
wg-inspector-back = Put back the prototype's value: { $original }
wg-inspector-set-none = Set to None
wg-inspector-write = Set (Enter)
wg-inspector-drop = Drop What You Typed
wg-inspector-pick = Pick from a List
wg-inspector-pick-title = Pick a Prototype
wg-inspector-pick-search = Search by name or ID
wg-inspector-pick-count = Showing { $shown } of { $total }
wg-inspector-entry-key = Key
wg-inspector-entry-text = New entry
wg-inspector-entry-add = Add
wg-inspector-entry-remove = Remove from the List

wg-inspector-many-tooltip = Change on Many Entities
wg-inspector-many-title = Change { $field } on Many Entities
wg-inspector-many-value = New Value
wg-inspector-many-all = Pick All
wg-inspector-many-none = Pick None
wg-inspector-many-apply = Change All Picked
wg-inspector-many-count = { $count } of { $total } picked
wg-inspector-many-count-cut = { $count } picked; the first { $listed } of { $total } are listed
wg-inspector-many-warning =
    { $count ->
        [one] This sets { $field } to "{ $value }" on 1 entity.
       *[other] This sets { $field } to "{ $value }" on { $count } entities at once.
    }
wg-inspector-scope-shipprototype = Same Prototype on This Ship
wg-inspector-scope-shipcomponent = Same Component on This Ship
wg-inspector-scope-mapprototype = Same Prototype on This Map

wg-inspector-history = Your Changes
wg-inspector-history-empty = None yet. Every change is written to the admin log.
wg-inspector-history-line = { $field }: { $old } to { $new }
wg-inspector-history-entry-added = { $field }: added { $entry }
wg-inspector-history-entry-removed = { $field }: removed { $entry }
wg-inspector-history-added = Added { $component }
wg-inspector-history-removed = Removed { $component }
wg-inspector-history-many =
    { $count ->
        [one] { $field } on 1 entity
       *[other] { $field } on { $count } entities
    }
wg-inspector-history-many-old = what each had before
wg-inspector-undo = Undo

wg-inspector-done-same = It already has that value.
wg-inspector-done-set = { $field } is now { $value }.
wg-inspector-done-emptied = { $field } is now empty.
wg-inspector-done-entry-added = Added to { $field }.
wg-inspector-done-entry-removed = Removed from { $field }.
wg-inspector-done-added = Added { $component }.
wg-inspector-done-removed = Removed { $component }.
wg-inspector-done-undo = The change was undone.
wg-inspector-done-many-started =
    { $count ->
        [one] Writing to 1 entity.
       *[other] Writing to { $count } entities.
    }
wg-inspector-done-many = Changed: { $count }. Had it already: { $same }. Failed: { $failed }.
wg-inspector-done-many-undo = Put back: { $count }. Failed: { $failed }.

wg-inspector-refuse-flag = Changing values needs the VarEdit flag.
wg-inspector-refuse-needs = Needs the { $flag } flag.
wg-inspector-refuse-gone = This entity no longer exists.
wg-inspector-refuse-path = There is no such value on this entity any more.
wg-inspector-refuse-changed = It has changed since you saw it. Look again, then retry.
wg-inspector-refuse-readonly = This value can't be changed here.
wg-inspector-refuse-kept = The game didn't take this value. The old one stays.
wg-inspector-refuse-failed = The game failed to take this value. The error is in the server log.
wg-inspector-refuse-null = This value can't be none.
wg-inspector-refuse-long = That is longer than { $max } characters.
wg-inspector-refuse-type = Values of the type { $type } can't be typed in.
wg-inspector-refuse-bool = Type true or false.
wg-inspector-refuse-number = That isn't a number.
wg-inspector-refuse-whole = Type a whole number from { $min } to { $max }.
wg-inspector-refuse-between = Type a number from { $min } to { $max }.
wg-inspector-refuse-enum = Type one of these: { $names }
wg-inspector-refuse-prototype = There is no { $kind } prototype with the ID "{ $id }".
wg-inspector-refuse-entity-number = Type the number of an entity, or 0 for none.
wg-inspector-refuse-entity = There is no entity { $entity }.
wg-inspector-refuse-coordinates = Type the number of an entity to stand on, then x and y: 123, 4.5, -2
wg-inspector-refuse-format = That can't be read as { $type }.
wg-inspector-refuse-format-why = That can't be read as { $type }: { $why }
wg-inspector-refuse-yaml = Anchors and aliases aren't allowed, nor more than { $max } levels.
wg-inspector-refuse-key = The key doesn't fit. { $reason }
wg-inspector-refuse-key-used = There is already an entry with the key "{ $key }".
wg-inspector-refuse-component-unknown = There is no component named { $component }.
wg-inspector-refuse-component-fixed = { $component } can't be added or removed.
wg-inspector-refuse-component-has = The entity already has { $component }.
wg-inspector-refuse-component-missing = The entity doesn't have { $component }.
wg-inspector-refuse-component-failed = { $component } failed part way. The error is in the server log.
wg-inspector-refuse-undo-unknown = This change can't be undone any more.
wg-inspector-refuse-undo-gone = It can't be undone: what it changed is gone or can't be put back.
wg-inspector-refuse-undo-changed = It can't be undone: the value has changed since.
wg-inspector-refuse-busy = Your last change to many entities is still being written.
wg-inspector-refuse-many = This value can't be changed on many entities at once.
wg-inspector-refuse-many-count = Pick between 1 and { $max } entities.

wg-inspector-card-battery = Battery
wg-inspector-card-battery-charge = Charge: { $charge } of { $max } J ({ $percent }%)
wg-inspector-card-battery-recharge = Recharge
wg-inspector-card-battery-drain = Drain
wg-inspector-card-battery-set = Set Charge
wg-inspector-card-battery-done = The battery now has { $charge } J.

wg-inspector-card-door = Door
wg-inspector-card-door-state = State: { $state }
wg-inspector-card-door-open = Open
wg-inspector-card-door-close = Close
wg-inspector-card-door-opened = The door opens.
wg-inspector-card-door-shut = The door closes.
wg-inspector-card-door-stuck = The door can't move from this state.
wg-inspector-card-door-bolted = The bolts are down.
wg-inspector-card-door-unbolted = The bolts are up.
wg-inspector-card-door-bolt = Bolt
wg-inspector-card-door-unbolt = Unbolt
wg-inspector-card-door-unpowered = The bolts didn't move. They need power.

wg-inspector-card-container = Contents
wg-inspector-card-container-name = { $id } ({ $count })
wg-inspector-card-container-more = Only the first { $max } lines are shown. Open an item to see inside it.
wg-inspector-card-container-put = Put in New Item
wg-inspector-card-container-put-done = { $item } is inside.
wg-inspector-card-container-full = It doesn't fit in there.
wg-inspector-card-container-take = Take Out
wg-inspector-card-container-take-done = { $item } was taken out.
wg-inspector-card-container-held = { $item } can't be taken out.

wg-inspector-card-solution = Liquids
wg-inspector-card-solution-name = { $name }: { $volume } of { $max } u
wg-inspector-card-solution-reagent = { $name }: { $amount } u
wg-inspector-card-solution-fill = Fill
wg-inspector-card-solution-full = There is no room left in it.
wg-inspector-card-solution-empty = Empty
wg-inspector-card-solution-remove = Remove
wg-inspector-card-solution-done = Changed what is in { $name }.
