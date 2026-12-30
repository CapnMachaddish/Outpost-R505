wg-chat-input-compose-tooltip = Open a bigger editor for long messages. Click again to close it.
wg-chat-input-emoji-tooltip = Add an emoji. Emoji work in LOOC and OOC.
wg-chat-input-help-tooltip = Prefixes, keys and formatting.
wg-chat-input-filter-tooltip = Choose which channels this tab shows, and which words get a message highlighted.

wg-chat-help-prefix-line = [bold]{ $prefix }[/bold]  { $channel }
wg-chat-help-text =
    { "" }[bold]Writing in chat[/bold]
    { "" }[color=#a0a0a0]Enter sends. Shift+Enter starts a new line, which emotes, subtle emotes and LOOC keep. Up and Down bring back earlier messages. Ctrl+Backspace deletes a word. Escape keeps your draft, unless Options says to clear it.[/color]

    { "" }[bold]Start a message with a prefix to pick its channel[/bold]
    { $prefixes }
    { "" }[color=#a0a0a0]Radio: type a colon and the channel's key, like :e for Engineering. A lone ; uses your headset's main channel.[/color]

    { "" }[bold]Formatting[/bold]
    |italic|  +bold+  ^small^
    { "" }[color=#a0a0a0]They stack: +bold with |italic| inside+ shows both. Put ~ before a symbol to type it as itself, like ~+.[/color]

    { "" }[bold]Color and effects[/bold]
    { "" }\[color=red][color=red]words[/color]\[/color]
    { "" }\[gradient=#ff4040,#4080ff]words\[/gradient]
    { "" }\[rainbow]words\[/rainbow]  \[shake]  \[wave]  \[scramble]
    { "" }[color=#a0a0a0]Color names and hex codes work, and a gradient takes 2 to 8 of them. These work in speech, whispers, emotes, subtle emotes, on the radio and on paper, and the composer has buttons for them.[/color]

    { "" }[bold]Speaking in an emote[/bold]
    { "" }*leans in. "Over here." She waves.
    { "" }[color=#a0a0a0]Words in quotes are said aloud, in your language and accent. People who don't know the language hear them garbled.[/color]

    { "" }[bold]Acting while you speak[/bold]
    { "" }sighs over the frequency*Hey, where is everyone?
    { "" }[color=#a0a0a0]In Local, a whisper or on the radio, what comes before the * takes the place of "says": Name sighs over the frequency, "Hey, where is everyone?"[/color]

wg-chat-compose-title = Compose message
wg-chat-compose-placeholder = Write your message here. Pick its channel at the top right. A prefix at the start of the message overrides that.
wg-chat-compose-hint = Ctrl+Enter sends. Closing keeps your draft.
wg-chat-compose-to = To:
wg-chat-compose-channel-tooltip = Where this message goes. It starts on the chat box's channel, and your radio channels are listed under Radio.
wg-chat-compose-bold-tooltip = Bold. Puts + around the selected text. Press again to take it off. With nothing selected, adds a pair to type between.
wg-chat-compose-italic-tooltip = Italic. Puts | around the selected text. Press again to take it off. With nothing selected, adds a pair to type between.
wg-chat-compose-small-tooltip = Small. Puts ^ around the selected text. Press again to take it off. With nothing selected, adds a pair to type between.
wg-chat-compose-note-plain = { $channel } has no formatting, so + | and ^ show as typed.
wg-chat-compose-note-folded = { $channel } messages are one line. New lines become spaces.
wg-chat-compose-note-plain-folded = { $channel } has no formatting and its messages are one line. New lines become spaces.
wg-chat-compose-preview = As others will see it
wg-chat-compose-preview-empty = Your message will show here the way it will look in chat.
wg-chat-compose-send = Send
wg-chat-compose-sent-tooltip = Sent messages. Pick one to put it back in the editor.
wg-chat-compose-sent-empty = Nothing sent from the composer yet.
wg-chat-compose-sent-entry = { $channel }: { $line }
wg-chat-compose-remaining = { $remaining } characters left

wg-chat-selector-radio-row = { "  " }:{ $key }  { $name }
wg-chat-selector-radio-row-tooltip = Send on { $name } until you pick another channel.
wg-chat-selector-override = → { $name }
wg-chat-selector-override-tooltip = The prefix you typed sends this message here instead of { $selected }.
wg-chat-selector-remaining-tooltip = { $remaining } characters left on { $channel }.

ui-options-wg-chat-show-remaining = Show Characters Left in the Channel Button
ui-options-wg-chat-show-remaining-low = Below a Fifth of the Limit
ui-options-wg-chat-show-remaining-always = Always While Typing
ui-options-wg-chat-show-remaining-never = Never, Only the Bar
ui-options-wg-chat-escape-clears = Escape Clears What You Typed
ui-options-wg-chat-ghost-hide-subtle = Hide Subtle Emotes While a Ghost
ui-options-wg-chat-ghost-hide-subtle-tooltip = As a ghost or observer you won't see other players' Subtle emotes. AGS emotes are never shown to ghosts anyway.

wg-chat-refused-channel = You can't send on { $channel } right now. Your message is still in the box.
wg-chat-refused-empty = There's nothing to send.

wg-chat-channel-desc-Local = Speak out loud. Everyone in earshot hears you.
wg-chat-channel-desc-Whisper = Speak quietly. Only people right next to you hear it clearly.
wg-chat-channel-desc-Emotes = Describe what your character does. Words in "quotes" are said aloud.
wg-chat-channel-desc-Subtle = An emote for the people right next to you. It opens the composer, where you pick who sees it.
wg-chat-channel-desc-Radio = Talk over your headset. Pick a channel below, or start your message with its key.
wg-chat-channel-desc-CollectiveMind = Speak to your collective mind.
wg-chat-channel-desc-LOOC = Out-of-character chat with players nearby.
wg-chat-channel-desc-SubtleOOC = Out-of-character chat with the players right next to you. Admins see it too.
wg-chat-channel-desc-OOC = Out-of-character chat with everyone on the server.
wg-chat-channel-desc-Dead = Talk with other ghosts.
wg-chat-channel-desc-Admin = Talk with the other admins.
wg-chat-channel-desc-Event = Talk with event staff.
