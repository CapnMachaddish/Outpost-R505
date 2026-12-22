wg-subtle-verb = Subtle emote
wg-subtle-verb-message = Do something that only the people right next to you notice.
wg-subtle-cannot-emote = You can't do that right now.
wg-ags-target-lost = Your emote wasn't sent. That person is too far away or out of sight.

## the composer's target list
wg-subtle-compose-title = Subtle emote
wg-ags-compose-title = AGS emote (hidden from ghosts)
wg-subtle-reach-subtle = Subtle: 1-Tile Range, ghosts see it
wg-subtle-reach-near = AGS: 1-Tile Range
wg-subtle-reach-tile = AGS: Same Tile
wg-subtle-reach-person = AGS: { $name }
wg-subtle-reach-people = People in view:
wg-subtle-reach-nobody = { "  " }Nobody else is in view
wg-subtle-reach-leave = Another channel...
wg-subtle-reach-subtle-tooltip = Everyone right next to you sees it, and so do ghosts.
wg-subtle-reach-near-tooltip = Everyone right next to you sees it. Ghosts never do.
wg-subtle-reach-tile-tooltip = Only the people on your tile see it. Ghosts never do.
wg-subtle-reach-person-tooltip = Only { $name } sees it, if they're still in view when you send it. Ghosts never do.
wg-subtle-reach-leave-tooltip = Write on another channel instead.
wg-subtle-reach-tooltip = Who sees this emote. Subtle goes to everyone next to you, and ghosts can see it. AGS (Anti-Ghost Subtle) is hidden from ghosts: send it to everyone next to you, to everyone on your tile, or to one person from the list of people in view.
wg-subtle-refresh = Refresh
wg-subtle-refresh-tooltip = Check who is in view now. The list also updates every few seconds.
wg-subtle-note = Only the people you pick see this. Someone you name has to be in view when you send it.
wg-subtle-note-ghosts = Everyone next to you sees this, and ghosts do too. Pick an AGS to hide it from ghosts.

## keybind
ui-options-function-wg-open-subtle = Write a Subtle Emote
ui-options-function-wg-open-ags = Write an AGS Emote (Hidden from Ghosts)

# WOLFGATE(ChatFormatting): unescaped message for emphasis BBCode
wg-subtle-wrap-message = [italic][color=#c9a9d6]{ PROPER($entity) ->
    *[false] The [bolditalic]{$entityName}[/bolditalic] {$message}[/color][/italic]
     [true] [bolditalic][Name]{CAPITALIZE($entityName)}[/Name][/bolditalic] {$message}[/color][/italic]
    }

## chat channel
hud-chatbox-select-channel-Subtle = Subtle
hud-chatbox-channel-Subtle = Subtle

## subtle command
cmd-subtle-desc = Performs an action that only the players right next to you, and ghosts, see.
cmd-subtle-help = Usage: {$command} <action>
cmd-subtle-hint = <action>

## AGS (Anti-Ghost Subtle) command, and subtler, its old name
cmd-ags-desc = Performs an Anti-Ghost Subtle: an action no ghost sees, for the players next to you, on your tile, or one person in view.
cmd-ags-help = Usage: {$command} <near|tile|entity id> <action>
cmd-ags-hint-reach = near, tile, or a person's entity id
cmd-ags-hint = <action>
cmd-subtler-desc = The old name of ags. Performs an action no ghost sees.
cmd-subtler-help = Usage: {$command} <near|tile|entity id> <action>

# An AGS reads in its own colour, so it's never mistaken for a Subtle that ghosts see.
wg-ags-wrap-message = [italic][color=#e3a3c7]{ PROPER($entity) ->
    *[false] The [bolditalic]{$entityName}[/bolditalic] {$message}[/color][/italic]
     [true] [bolditalic][Name]{CAPITALIZE($entityName)}[/Name][/bolditalic] {$message}[/color][/italic]
    }

## subtle LOOC
wg-sooc-wrap-message = SOOC: [bold]{$entityName}:[/bold] {$message}
wg-sooc-wrap-message-admin = SOOC: [bold]{$entityName} ({$player}):[/bold] {$message}
hud-chatbox-select-channel-SubtleOOC = SOOC
hud-chatbox-channel-SubtleOOC = SOOC
cmd-sooc-desc = Sends LOOC that only the players right next to you and admins see.
cmd-sooc-help = Usage: {$command} <message>
cmd-sooc-hint = <message>
