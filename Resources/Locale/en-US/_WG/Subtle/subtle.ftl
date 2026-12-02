wg-subtle-verb = Subtle emote
wg-subtle-verb-message = Do something that only the people right next to you notice.
wg-subtle-cannot-emote = You can't do that right now.
wg-subtler-target-lost = Your emote wasn't sent. That person is too far away or out of sight.

## the composer's target list
wg-subtle-compose-title = Subtle emote
wg-subtle-reach-subtle = Subtle: 1-Tile Range, ghosts see it
wg-subtle-reach-near = Subtler: 1-Tile Range
wg-subtle-reach-tile = Subtler: Same Tile
wg-subtle-reach-person = Subtler: { $name }
wg-subtle-reach-people = People in view:
wg-subtle-reach-nobody = { "  " }Nobody else is in view
wg-subtle-reach-leave = Another channel...
wg-subtle-reach-tooltip = Who sees this emote. Subtle goes to everyone next to you, and ghosts can see it. Subtler is hidden from ghosts: send it to everyone next to you, to everyone on your tile, or to one person from the list of people in view.
wg-subtle-refresh = Refresh
wg-subtle-refresh-tooltip = Check who is in view now. The list also updates every few seconds.
wg-subtle-note = Only the people you pick see this. Someone you name has to be in view when you send it.
wg-subtle-note-ghosts = Everyone next to you sees this, and ghosts do too. Pick a Subtler to hide it from ghosts.

## keybind
ui-options-function-wg-open-subtle = Write a subtle emote

# WOLFGATE(ChatFormatting): unescaped message for emphasis BBCode
wg-subtle-wrap-message = [italic][color=#c9a9d6]{ PROPER($entity) ->
    *[false] The {$entityName} {$message}[/color][/italic]
     [true] {CAPITALIZE($entityName)} {$message}[/color][/italic]
    }

## chat channel
hud-chatbox-select-channel-Subtle = Subtle
hud-chatbox-channel-Subtle = Subtle

## subtle command
cmd-subtle-desc = Performs an action that only the players right next to you, and ghosts, see.
cmd-subtle-help = Usage: {$command} <action>
cmd-subtle-hint = <action>

## subtler command
cmd-subtler-desc = Performs an action no ghost sees, for the players next to you, on your tile, or one person in view.
cmd-subtler-help = Usage: {$command} <near|tile|entity id> <action>
cmd-subtler-hint-reach = near, tile, or a person's entity id
cmd-subtler-hint = <action>

## subtle LOOC
wg-sooc-wrap-message = SOOC: [bold]{$entityName}:[/bold] {$message}
wg-sooc-wrap-message-admin = SOOC: [bold]{$entityName} ({$player}):[/bold] {$message}
hud-chatbox-select-channel-SubtleOOC = SOOC
hud-chatbox-channel-SubtleOOC = SOOC
cmd-sooc-desc = Sends LOOC that only the players right next to you and admins see.
cmd-sooc-help = Usage: {$command} <message>
cmd-sooc-hint = <message>
