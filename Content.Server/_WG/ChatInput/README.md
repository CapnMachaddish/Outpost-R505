# ChatInput

The chat input box. `WGChatInputEdit` replaces the single-line input: it grows to four lines as you type and then
scrolls. Enter sends, Shift+Enter (`WGChatNewline`) starts a new line, and Up/Down bring back earlier messages while the
text fits on one line, while it shows an earlier message as sent, or from the first or last character. Ctrl+Backspace
deletes the word before the caret (`WGTextWords`). Escape keeps the draft unless "Escape clears what you typed" is on in
Options (`wg.chat.escape_clears`). New lines are kept in emotes, subtle emotes and LOOC; other channels join them with
spaces when the message is sent (`ChatUIController.WgFoldNewlines`).

## Keys

- **Enter.** Return is bound to both `TextNewline` and `TextSubmit` at the same priority. The engine tries a key's
  bindings in an order that depends on the player's saved keybinds and stops at the first one handled, so the input
  sends on either; a held Enter sends once, and only a focused box sends (a key goes to the control under the mouse
  when nothing has the keyboard) (`WGChatInputEdit.EditKeyBindDown`). A composer opened by that Enter, for a Subtle,
  ignores its key repeats until it is let go. Before this, a player whose keybinds put
  `TextNewline` first couldn't send at all until they deleted their keybinds file.
- **Ctrl+Backspace.** The engine's `TextEdit` deletes nothing with the caret at the end of the text (it checks
  `Index < TextLength` where it means `> 0`), so the input and the composer delete the word themselves, by the engine's
  own word rule (`WGChatInputEdit.WordBackspace`, `WGTextWords`). Drop this once the engine is fixed.
- **Shift+Enter.** `WGChatNewline` is Shift+Return, a larger combo than Return, and the engine drops the plain Return
  bindings when a larger combo matches unless it has `allowSubCombs`. It has it, so in any other text box (the ahelp,
  the feedback windows) Shift+Enter falls through to `TextNewline` and starts a new line as it always did.
- **Diagnostics.** An F1 report records the bindings on Enter and T in the order the engine tries them, marking rebound
  and held ones (`FeedbackUIController.KeyBindingOrder`).

An empty box is one line whatever its width: its lines are counted from the typed text only, and the placeholder is
cut to fit with an ellipsis (`WGChatInputEdit.FitPlaceholder`). The engine's text box always draws its scroll bar, so
the input hides it until the text runs past the four lines.

Beside the input:
- the channel selector shows the channel's icon, a divider and its name, tinted its colour, and along its foot a bar of
  the characters left for the channel the message will go to (`ChannelSelectorButton.Counter.cs`, fed by
  `ChatInputBox.WgUpdateCounter` with `WGChatLimits.MaxFor`). Below a fifth of the limit the name gives way to the count,
  in orange, and red past the limit (`WGChatRemaining`). "Show characters left" in Options makes it always or never;
- the compose button opens the composer, `WGChatComposeWindow`. It is held down while a composer is open, and pressing it
  again closes the composer, which keeps its draft (`ChatInputBox.WgToggleComposer`);
- the help button opens `WGChatHelpPopup`: the channel prefixes, radio keys, emphasis syntax and the input's keys;
- the filter button has a tooltip.

The compose, help and filter buttons are one strip (`ChatInputBox.WgButtons`): no gaps, each its icon and a 5 px margin, drawn
as pieces of one bar with only the ends rounded (`WgStripBox`). The row is lined up in `ChatInputBox.WgEvenRow`: the
three take the size of the largest of them, and the channel selector and a one-line input take their height.
Everything beside the input sits at the bottom of the row, so the buttons stay where they are while the input grows
upwards, level with its last line. The sizes are measured from the buttons as styled.

## Refused messages

A message that isn't sent stays where it was typed, and that box flashes red and shakes for 0.4 s (`WGChatFlash`,
`ChatInputBox.WgFlashRefused`, `WGChatComposeWindow.FlashRefused`).

- What the client can tell is caught before anything is sent: over the limit, nothing to send, a channel the body
  can't use, or OOC or LOOC switched off (`ChatUIController.WgCannotSend`).
- The server tells the sender's client with `WGChatRefusedEvent` (`WGChatRefusalSystem`, `IChatManager.WgRefuse`) when
  it refuses: the count or size rate limit, a length limit, a body that can't speak or emote (muted, say), and a
  subtle emote's own checks. The client remembers the last message it sent for three seconds
  (`ChatUIController.WgOnRefused`) and puts it back: into the chat box if that is still empty, or into a reopened
  composer set as it was. The event carries no text, so a refusal of something else within those seconds, such as a
  rate-limited emote key, brings the last message back too.

## The composer

`WGChatComposeWindow` is a larger editor for long messages, such as subtle emotes of several paragraphs. Enter (or
Shift+Enter, as in the chat box) starts a new line and Ctrl+Enter sends. Closed without sending, it keeps its draft
and channel apart from the chat box (`ChatUIController.WgComposerDraft`), and the next composer starts from it; nothing
goes back into the chat box. With no draft of its own it takes the chat box's when it opens. Writing in it shows the
typing indicator, as the chat box does.

- It picks its own channel from a list at the top right, starting on the chat box's. The list has the player's radio
  channels under Radio, in the channel selector's order, and a message sent on one goes out with its key
  (`ChannelSelectorButton.WgRadioPrefix`). A prefix at the start of the message still wins, and is shown beside the
  list. Its entries look as the channel list's rows do, with the same icons, colours and descriptions on hover, and the
  list's face takes the colour the channel selector would (`WGIconOptionButton`).
- Picking Subtle, or opening it for a subtle emote, swaps the channel list for the target list (see
  `Content.Server/_WG/Subtle`): Subtle, AGS for the tiles around or the same tile, then under a "People in view"
  heading an AGS for each person, or a line saying nobody is, and a way back to the channels. The composer asks the
  server who is in view when it opens, every three seconds after that, and on Refresh. A subtle draft is kept aside
  (`ChatUIController.WgSubtleDraft`), never in the chat box, where it could go out on another channel. A new subtle
  emote starts on the target last picked (`ChatUIController.WgLastSubtleChoice`); a person no longer in view gives way to
  an AGS for the tiles around, so it stays hidden from ghosts. While an AGS is picked the title says so and the editor
  has a frame in the AGS colour. Each AGS entry starts with a crossed-out sign and a ghost in the AGS colour
  (`WGCrossOutGlyph`), Subtle with its own icon, and each says on hover who sees it. The AGS key opens the composer on
  an AGS (`WGChatComposeWindow.PickAgs`).
- Bold, Italic and Small buttons put the emphasis delimiters around the selection, take them off again, or start an
  empty pair at the caret (`WGChatFormatEdit`, a pure helper with unit tests). They read the same spans the converter
  does (`WGChatEmphasis.Spans`), so the result always nests: a selection that cuts through an emphasised stretch takes
  all of it, the same emphasis inside a stretch is taken out of it, and one inside the selection is absorbed. They are
  off on channels that show the delimiters as typed.
- The preview shows the message as the chat log will, for the channel it is going to (`WGChatPreview`): the channel's
  own wrap, colour and font, built from the same Fluent strings the server uses, with new lines kept or joined as the
  channel does. Subtle, emotes, LOOC, SOOC, OOC, speech and whispers have their wraps; other channels show the text in
  the channel's colour. What only the server knows isn't shown: word replacements, accents, languages, a voice mask,
  and the capital letter and full stop speech gets.
- A note under the editor says when the channel shows the delimiters as typed or joins new lines.

The engine's `TextEdit` draws all its text in one font and colour, so the editor shows the delimiters and the preview
shows the result; formatting can't be drawn in the text box itself.

The emphasis conversion lives in Shared (`WGChatEmphasis`), so the preview converts emphasis exactly as the server does.

## The channel selector

The channel selector opens a list in columns, each channel with its prefix and a description tooltip
(`wg-chat-channel-desc-*`). The first column is Local, Whisper, Emotes and Subtle, then LOOC and SOOC, then OOC, Dead,
Admin and Event. Beside it stands Radio with the player's own radio channels, read from the headset in their ears slot
and a borg's built-in radio (`ChatUIController.WgRadioChannels`, sorted by name), and Collective Mind when the body has
one. More than twelve rows of radio start another column. The list opens left of the button, its foot level with the
button's, so it covers none of the chat; it is moved just clear of the chat window's frame when the window's left
edge is the one the button sits on (`WgWindowSlack`). With no room on the left it opens right of that window, or above
the button, and it is always moved as far as it takes to stay on the screen (`ChannelSelectorButton.WgPopupOrigin`).
It used to be placed by the chat window's box alone, which can stand away from the button (docked in the cockpit, or
shrunk while its log is collapsed or popped out), and some players got the list in the middle of the screen.

The button shows the channel's icon and name over a bar of the characters left. The bar is always there, full while
the box is empty, and is a control laid out under the label (`WGRemainingBar`), so it shows wherever the label does.

`WGChatChannelOrder` (Shared) is the one order for this list and the composer's: it turns the usable channels and
radio channels into rows with a column and group. The upstream `ChannelSelectorOrder` is still what the cycle-channel
keys step through.

Picking a radio channel keeps Radio on it (`ChannelSelectorButton.WgSelectedRadio`), so messages go out with its key
until another channel is chosen. When a typed prefix sends a message somewhere other than the selected channel, the
button shows "→ channel" with a tooltip saying so. A ghost's Local is dead chat: the Local key selects Dead, and a
message on Local goes through as the server sends it (`ChatUIController.MapLocalIfGhost`).

## Icons

Every chat channel, radio channel and the input's three buttons have a Font Awesome Free glyph, drawn white and tinted
where it is shown (`WGChatChannelIcons`): on the selector, beside each row of the channel list, and in the button strip.
A radio channel names its own with `wgIcon` on its `radioChannel` prototype; one without falls back to a headset.

The icons live in `Resources/Textures/_WG/ChatInput/Icons` as SVGs and 32 px PNGs drawn at 16 px with linear filtering,
made by `Tools/_WG/ChatInput/gen_chat_icons.py` from the Font Awesome Free 6.7.2 package. To add one, add its name to the
script's list and run it (its docstring has the steps).

## Credits

- Icons: [Font Awesome Free](https://fontawesome.com) 6.7.2 by Fonticons, Inc., CC BY 4.0 (the icons; the fonts are
  SIL OFL 1.1 and aren't used). Licence text in `Resources/Textures/_WG/ChatInput/Icons/LICENSE-FontAwesome.txt`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/ChatInput/ChatManager.Refusal.cs`](ChatManager.Refusal.cs)
- [`Content.Server/_WG/ChatInput/ChatSystem.Refusal.cs`](ChatSystem.Refusal.cs)
- [`Content.Server/_WG/ChatInput/WGChatRefusalSystem.cs`](WGChatRefusalSystem.cs)

### Shared

- [`Content.Shared/_WG/ChatInput/WGChatChannelOrder.cs`](../../../Content.Shared/_WG/ChatInput/WGChatChannelOrder.cs)
- [`Content.Shared/_WG/ChatInput/WGChatFlash.cs`](../../../Content.Shared/_WG/ChatInput/WGChatFlash.cs)
- [`Content.Shared/_WG/ChatInput/WGChatFormatEdit.cs`](../../../Content.Shared/_WG/ChatInput/WGChatFormatEdit.cs)
- [`Content.Shared/_WG/ChatInput/WGChatInputCVars.cs`](../../../Content.Shared/_WG/ChatInput/WGChatInputCVars.cs)
- [`Content.Shared/_WG/ChatInput/WGChatRefusedEvent.cs`](../../../Content.Shared/_WG/ChatInput/WGChatRefusedEvent.cs)
- [`Content.Shared/_WG/ChatInput/WGTextWords.cs`](../../../Content.Shared/_WG/ChatInput/WGTextWords.cs)

### Client

- [`Content.Client/_WG/ChatInput/ChannelSelectorButton.Counter.cs`](../../../Content.Client/_WG/ChatInput/ChannelSelectorButton.Counter.cs)
- [`Content.Client/_WG/ChatInput/ChannelSelectorButton.Radio.cs`](../../../Content.Client/_WG/ChatInput/ChannelSelectorButton.Radio.cs)
- [`Content.Client/_WG/ChatInput/ChannelSelectorPopup.Columns.cs`](../../../Content.Client/_WG/ChatInput/ChannelSelectorPopup.Columns.cs)
- [`Content.Client/_WG/ChatInput/ChatInputBox.Extras.cs`](../../../Content.Client/_WG/ChatInput/ChatInputBox.Extras.cs)
- [`Content.Client/_WG/ChatInput/ChatUIController.ChatInput.cs`](../../../Content.Client/_WG/ChatInput/ChatUIController.ChatInput.cs)
- [`Content.Client/_WG/ChatInput/ChatUIController.Radio.cs`](../../../Content.Client/_WG/ChatInput/ChatUIController.Radio.cs)
- [`Content.Client/_WG/ChatInput/WGChatChannelIcons.cs`](../../../Content.Client/_WG/ChatInput/WGChatChannelIcons.cs)
- [`Content.Client/_WG/ChatInput/WGChatComposeWindow.cs`](../../../Content.Client/_WG/ChatInput/WGChatComposeWindow.cs)
- [`Content.Client/_WG/ChatInput/WGChatHelpPopup.cs`](../../../Content.Client/_WG/ChatInput/WGChatHelpPopup.cs)
- [`Content.Client/_WG/ChatInput/WGChatInputEdit.cs`](../../../Content.Client/_WG/ChatInput/WGChatInputEdit.cs)
- [`Content.Client/_WG/ChatInput/WGChatPreview.cs`](../../../Content.Client/_WG/ChatInput/WGChatPreview.cs)
- [`Content.Client/_WG/ChatInput/WGChatRefusedSystem.cs`](../../../Content.Client/_WG/ChatInput/WGChatRefusedSystem.cs)
- [`Content.Client/_WG/ChatInput/WGIconOptionButton.cs`](../../../Content.Client/_WG/ChatInput/WGIconOptionButton.cs)
- [`Content.Client/_WG/ChatInput/WGRemainingBar.cs`](../../../Content.Client/_WG/ChatInput/WGRemainingBar.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/ChatInput/WGChannelSelectorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/ChatInput/WGChannelSelectorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/ChatInput/WGChatInputTest.cs`](../../../Content.IntegrationTests/Tests/_WG/ChatInput/WGChatInputTest.cs)

### Unit tests

- [`Content.Tests/_WG/ChatInput/WGChatChannelOrderTest.cs`](../../../Content.Tests/_WG/ChatInput/WGChatChannelOrderTest.cs)
- [`Content.Tests/_WG/ChatInput/WGChatFlashTest.cs`](../../../Content.Tests/_WG/ChatInput/WGChatFlashTest.cs)
- [`Content.Tests/_WG/ChatInput/WGChatFormatEditTest.cs`](../../../Content.Tests/_WG/ChatInput/WGChatFormatEditTest.cs)
- [`Content.Tests/_WG/ChatInput/WGChatRemainingTest.cs`](../../../Content.Tests/_WG/ChatInput/WGChatRemainingTest.cs)
- [`Content.Tests/_WG/ChatInput/WGTextWordsTest.cs`](../../../Content.Tests/_WG/ChatInput/WGTextWordsTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/ChatInput/chat-input.ftl`](../../../Resources/Locale/en-US/_WG/ChatInput/chat-input.ftl)

### Textures

- [`Resources/Textures/_WG/ChatInput/Icons/anchor.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/anchor.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/anchor.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/anchor.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/anchor.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/anchor.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/attributions.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/attributions.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/bell-concierge.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/bell-concierge.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/bell-concierge.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/bell-concierge.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/bell-concierge.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/bell-concierge.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/boxes-stacked.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/boxes-stacked.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/boxes-stacked.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/boxes-stacked.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/boxes-stacked.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/boxes-stacked.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/brain.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/brain.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/brain.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/brain.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/brain.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/brain.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/briefcase.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/briefcase.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/briefcase.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/briefcase.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/briefcase.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/briefcase.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/building-flag.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/building-flag.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/building-flag.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/building-flag.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/building-flag.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/building-flag.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/building.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/building.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/building.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/building.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/building.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/building.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/chess-king.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/chess-king.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/chess-king.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/chess-king.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/chess-king.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/chess-king.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/circle-question.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/circle-question.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/circle-question.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/circle-question.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/circle-question.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/circle-question.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/comment-dots.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/comment-dots.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/comment-dots.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/comment-dots.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/comment-dots.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/comment-dots.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/comment.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/comment.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/comment.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/comment.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/comment.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/comment.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/compass.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/compass.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/compass.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/compass.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/compass.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/compass.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/crown.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/crown.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/crown.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/crown.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/crown.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/crown.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/ear-listen.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/ear-listen.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/ear-listen.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/ear-listen.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/ear-listen.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/ear-listen.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/eye-low-vision.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/eye-low-vision.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/eye-low-vision.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/eye-low-vision.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/eye-low-vision.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/eye-low-vision.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/filter.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/filter.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/filter.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/filter.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/filter.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/filter.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/flask.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/flask.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/flask.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/flask.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/flask.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/flask.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/ghost.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/ghost.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/ghost.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/ghost.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/ghost.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/ghost.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/globe.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/globe.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/globe.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/globe.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/globe.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/globe.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/handcuffs.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/handcuffs.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/handcuffs.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/handcuffs.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/handcuffs.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/handcuffs.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/headset.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/headset.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/headset.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/headset.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/headset.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/headset.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/hourglass-half.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/hourglass-half.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/hourglass-half.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/hourglass-half.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/hourglass-half.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/hourglass-half.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/kit-medical.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/kit-medical.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/kit-medical.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/kit-medical.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/kit-medical.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/kit-medical.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/LICENSE-FontAwesome.txt`](../../../Resources/Textures/_WG/ChatInput/Icons/LICENSE-FontAwesome.txt)
- [`Resources/Textures/_WG/ChatInput/Icons/mask.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/mask.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/mask.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/mask.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/mask.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/mask.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/masks-theater.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/masks-theater.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/masks-theater.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/masks-theater.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/masks-theater.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/masks-theater.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/microchip.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/microchip.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/microchip.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/microchip.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/microchip.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/microchip.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/microphone-lines.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/microphone-lines.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/microphone-lines.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/microphone-lines.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/microphone-lines.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/microphone-lines.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/pen-to-square.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/pen-to-square.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/pen-to-square.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/pen-to-square.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/pen-to-square.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/pen-to-square.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/people-group.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/people-group.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/people-group.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/people-group.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/people-group.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/people-group.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/person-military-rifle.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/person-military-rifle.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/person-military-rifle.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/person-military-rifle.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/person-military-rifle.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/person-military-rifle.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/phone.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/phone.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/phone.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/phone.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/phone.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/phone.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/radio.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/radio.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/radio.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/radio.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/radio.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/radio.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/robot.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/robot.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/robot.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/robot.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/robot.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/robot.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/satellite-dish.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/satellite-dish.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/satellite-dish.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/satellite-dish.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/satellite-dish.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/satellite-dish.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/satellite.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/satellite.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/satellite.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/satellite.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/satellite.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/satellite.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/screwdriver-wrench.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/screwdriver-wrench.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/screwdriver-wrench.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/screwdriver-wrench.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/screwdriver-wrench.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/screwdriver-wrench.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/shield-halved.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/shield-halved.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/shield-halved.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/shield-halved.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/shield-halved.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/shield-halved.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/shuttle-space.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/shuttle-space.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/shuttle-space.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/shuttle-space.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/shuttle-space.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/shuttle-space.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/skull-crossbones.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/skull-crossbones.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/skull-crossbones.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/skull-crossbones.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/skull-crossbones.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/skull-crossbones.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/staff-snake.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/staff-snake.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/staff-snake.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/staff-snake.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/staff-snake.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/staff-snake.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/star.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/star.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/star.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/star.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/star.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/star.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/street-view.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/street-view.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/street-view.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/street-view.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/street-view.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/street-view.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/sun.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/sun.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/sun.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/sun.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/sun.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/sun.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/terminal.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/terminal.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/terminal.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/terminal.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/terminal.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/terminal.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/tower-broadcast.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/tower-broadcast.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/tower-broadcast.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/tower-broadcast.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/tower-broadcast.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/tower-broadcast.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/user-secret.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/user-secret.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/user-secret.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/user-secret.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/user-secret.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/user-secret.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/walkie-talkie.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/walkie-talkie.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/walkie-talkie.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/walkie-talkie.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/walkie-talkie.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/walkie-talkie.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/wand-magic-sparkles.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/wand-magic-sparkles.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/wand-magic-sparkles.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/wand-magic-sparkles.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/wand-magic-sparkles.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/wand-magic-sparkles.svg.192dpi.png.yml)
- [`Resources/Textures/_WG/ChatInput/Icons/worm.svg`](../../../Resources/Textures/_WG/ChatInput/Icons/worm.svg)
- [`Resources/Textures/_WG/ChatInput/Icons/worm.svg.192dpi.png`](../../../Resources/Textures/_WG/ChatInput/Icons/worm.svg.192dpi.png)
- [`Resources/Textures/_WG/ChatInput/Icons/worm.svg.192dpi.png.yml`](../../../Resources/Textures/_WG/ChatInput/Icons/worm.svg.192dpi.png.yml)

### Tools

- [`Tools/_WG/ChatInput/gen_chat_icons.py`](../../../Tools/_WG/ChatInput/gen_chat_icons.py)

## Non-modular edits

- [`Content.Client/Input/ContentContexts.cs`](../../../Content.Client/Input/ContentContexts.cs): Shift+Enter starts a new line in the chat input
- [`Content.Client/UserInterface/Systems/Chat/ChatUIController.cs`](../../../Content.Client/UserInterface/Systems/Chat/ChatUIController.cs)
  - a message that isn't sent flashes the box
  - a Subtle goes to the composer, an unusable channel keeps the text
  - the radio channel picked under Radio, else ";"
  - new lines only where a message may span them
- [`Content.Client/UserInterface/Systems/Chat/Controls/ChannelSelectorButton.cs`](../../../Content.Client/UserInterface/Systems/Chat/Controls/ChannelSelectorButton.cs)
  - partial, for the remembered radio channel
  - a radio channel picked under Radio
  - the channel's icon and the characters-left bar
  - the list is as tall as its channels and opens left of the button, clear of the chat
  - Subtle picked from the list opens its composer
  - leaving Radio forgets its picked channel
  - Radio shows its picked channel, and a typed prefix that overrides the selection says so
- [`Content.Client/UserInterface/Systems/Chat/Controls/ChannelSelectorItemButton.cs`](../../../Content.Client/UserInterface/Systems/Chat/Controls/ChannelSelectorItemButton.cs): a list reads down its left edge, and each channel says what it's for
- [`Content.Client/UserInterface/Systems/Chat/Controls/ChannelSelectorPopup.cs`](../../../Content.Client/UserInterface/Systems/Chat/Controls/ChannelSelectorPopup.cs)
  - partial, for the radio channel rows
  - shown when the body has a collective mind
  - the row holds columns of channels
  - the channels come out of their columns to be counted again
  - the channels go into columns, radio channels under Radio
- [`Content.Client/UserInterface/Systems/Chat/Controls/ChatInputBox.xaml.cs`](../../../Content.Client/UserInterface/Systems/Chat/Controls/ChatInputBox.xaml.cs)
  - partial, for the counter, composer and help
  - a box that grows to a few lines, with Enter to send and Shift+Enter for a new line
  - the growing input box
  - counter, composer and help buttons, and the row's alignment
- [`Content.Client/UserInterface/Systems/Chat/Widgets/ChatBox.xaml.cs`](../../../Content.Client/UserInterface/Systems/Chat/Widgets/ChatBox.xaml.cs)
  - was LineEditEventArgs
  - a ghost's Local key opens dead chat
  - was input.Text.Length
  - Escape keeps the draft unless the player asked for it cleared
- [`Content.Server/Chat/Managers/ChatManager.cs`](../../Chat/Managers/ChatManager.cs): the sender's client puts the text back
- [`Content.Server/Chat/Managers/ChatManager.RateLimit.cs`](../../Chat/Managers/ChatManager.RateLimit.cs): the sender's client is told, so it puts the text back
- [`Content.Server/Chat/Managers/IChatManager.cs`](../../Chat/Managers/IChatManager.cs): tells the sender's client its message was refused
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs): the sender's client puts the text back
- [`Content.Shared/Input/ContentKeyFunctions.cs`](../../../Content.Shared/Input/ContentKeyFunctions.cs): Shift+Enter starts a new line in the chat input
- [`Content.Shared/Radio/RadioChannelPrototype.cs`](../../../Content.Shared/Radio/RadioChannelPrototype.cs): the channel's icon in the chat channel selector
- [`Resources/keybinds.yml`](../../../Resources/keybinds.yml): Shift+Enter starts a new line in the chat input
- [`Resources/Prototypes/_FarHorizons/radio_channels.yml`](../../../Resources/Prototypes/_FarHorizons/radio_channels.yml): its icon in the chat box
- [`Resources/Prototypes/_Goobstation/radio_channels.yml`](../../../Resources/Prototypes/_Goobstation/radio_channels.yml): its icon in the chat box
- [`Resources/Prototypes/_Mono/radio_channels.yml`](../../../Resources/Prototypes/_Mono/radio_channels.yml): its icon in the chat box
- [`Resources/Prototypes/_NF/radio_channels.yml`](../../../Resources/Prototypes/_NF/radio_channels.yml): its icon in the chat box
- [`Resources/Prototypes/radio_channels.yml`](../../../Resources/Prototypes/radio_channels.yml): its icon in the chat box

<!-- WOLFGATE-GENERATED END -->
