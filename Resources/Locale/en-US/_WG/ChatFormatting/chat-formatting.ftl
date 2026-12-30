ui-options-wg-chat-style = Players' Styled Chat
ui-options-wg-chat-style-full = Colors and Moving Text
ui-options-wg-chat-style-colors = Colors Only, Text Stays Still
ui-options-wg-chat-style-off = Off, Plain Text
ui-options-wg-chat-style-brightness = Brighten Dark Chat Colors
ui-options-wg-chat-style-brightness-tooltip = How far colors players chose are lifted off the chat's dark background. 0% shows them as picked. Channel and language colors don't change.
ui-options-wg-chat-style-radio-voice = Show Voice Colors on Radio
ui-options-wg-chat-style-radio-voice-tooltip = Colors radio messages in the speaker's voice color instead of the channel's. Colors typed in a message show either way.

cmd-chatstyleblock-desc = Stops a player from styling their chat with colors and effects, or lets them again. It lasts across rounds.
cmd-chatstyleblock-help = Usage: { $command } <player> [blocked: true/false]
cmd-chatstyleblock-hint-player = <player>
cmd-chatstyleblock-hint-blocked = [blocked]
cmd-chatstyleblock-invalid-args = Give a player name or ID. You can also give true or false.
cmd-chatstyleblock-unknown = No player found for { $player }.
cmd-chatstyleblock-failed = The change wasn't saved. The cause is in the log.
cmd-chatstyleblock-blocked = { $player } can no longer style their chat. Their messages go out as plain text.
cmd-chatstyleblock-unblocked = { $player } can style their chat again.

wg-chat-compose-color-tooltip = Color. Opens a color picker. Apply colors the selected text, and applying the same color again takes it off. With nothing selected, it adds a pair of tags to type between.
wg-chat-compose-gradient-tooltip = Gradient. Opens a picker for 2 to 8 colors that blend across the selected text.
wg-chat-compose-effect-tooltip = Effect. Rainbow and moving text. Pick one for the selected text, or pick it again to take it off.

wg-chat-style-color-title = Text Color
wg-chat-style-gradient-title = Text Gradient
wg-chat-style-sample = This is how your words will look.
wg-chat-style-apply = Apply
wg-chat-style-remove = Remove Color
wg-chat-style-stop-add = Adds a color after the selected one.
wg-chat-style-stop-remove = Takes the selected color away.

wg-chat-style-palettes = Your Palettes
wg-chat-style-palettes-empty = None yet. Name the colors above and save them, or paste a palette someone shared.
wg-chat-style-palette-name = Palette name
wg-chat-style-palette-save = Save
wg-chat-style-palette-save-tooltip = Saves the colors above under this name. A palette with the same name is replaced.
wg-chat-style-palette-paste = Paste
wg-chat-style-palette-paste-tooltip = Adds palettes you copied as text, one to a line, like Ember: #ff4000, #ffc040
wg-chat-style-palette-use = Use
wg-chat-style-palette-copy = Copy
wg-chat-style-palette-copy-tooltip = Copies the palette as text, to share or keep.
wg-chat-style-palette-delete = Delete
wg-chat-style-palette-unnamed = Give the palette a name first.
wg-chat-style-palette-full = You can keep { $max } palettes. Delete one to make room.
wg-chat-style-palette-saved = Saved { $name }.
wg-chat-style-palette-copied = Copied { $name }.
wg-chat-style-palette-deleted = Deleted { $name }.
wg-chat-style-palette-none-pasted = There's no palette in what you copied.
wg-chat-style-palette-pasted = { $count ->
        [one] Added one palette.
       *[other] Added { $count } palettes.
    }

wg-chat-style-effect-rainbow = Rainbow
wg-chat-style-effect-rainbow-tooltip = A rainbow that drifts along the words.
wg-chat-style-effect-shake = Shake
wg-chat-style-effect-shake-tooltip = The letters tremble.
wg-chat-style-effect-wave = Wave
wg-chat-style-effect-wave-tooltip = The letters rise and fall.
wg-chat-style-effect-scramble = Scramble
wg-chat-style-effect-scramble-tooltip = A few letters at a time flicker to others. The words stay readable.
wg-voice-color-label = Voice Color
wg-voice-color-title = Voice Color
wg-voice-color-tooltip = The color or gradient your character speaks and whispers in. Colors you type in a message replace it, a language with its own color keeps that, and radio keeps the channel's color unless a listener turns voice colors on in their chat options. A voice mask hides it.
wg-voice-color-pick = Pick Colors
wg-voice-color-change = Change Colors
wg-voice-color-clear = None