# ChatInput

The chat input box. `WGChatInputEdit` replaces the single-line input: it grows to four lines as you type and then
scrolls. Enter sends, Shift+Enter (`WGChatNewline`) starts a new line, and Up/Down bring back earlier messages while the
text fits on one line. Escape keeps the draft unless `wg.chat.escape_clears` is on. New lines are kept in emotes, subtle
emotes and LOOC; other channels join them with spaces when the message is sent (`ChatUIController.WgFoldNewlines`).

An empty box is one line whatever its width: its lines are counted from the typed text only, and the placeholder is
cut to fit with an ellipsis (`WGChatInputEdit.FitPlaceholder`). The engine's text box always draws its scroll bar, so
the input hides it until the text runs past the four lines.

Beside the input:
- while there is text in the box, the channel selector shows the characters left for the channel the message will go
  to in place of the channel's name, in the channel's colour, a warning within 200 of the limit and red past it
  (`ChatInputBox.WgUpdateCounter`, `ChannelSelectorButton.WgSetRemaining`, using `WGChatLimits.MaxFor`);
- ✎ opens the composer, `WGChatComposeWindow`. It is held down while a composer is open, and pressing it again closes
  the composer, which keeps its draft (`ChatInputBox.WgToggleComposer`);
- ? opens `WGChatHelpPopup`: the channel prefixes, radio keys, emphasis syntax and the input's keys;
- the filter button has a tooltip.

The ✎, ? and filter buttons are one strip (`ChatInputBox.WgButtons`): no gaps, each its icon and a 5 px margin, drawn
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

`WGChatComposeWindow` is a larger editor for long messages, such as subtle emotes of several paragraphs. Enter starts a
new line and Ctrl+Enter sends. It takes the chat box's draft when it opens and gives it back, with its channel, when
closed without sending.

- It picks its own channel from a list at the top right, starting on the chat box's. The list has the player's radio
  channels under Radio, in the channel selector's order, and a message sent on one goes out with its key
  (`ChannelSelectorButton.WgRadioPrefix`). A prefix at the start of the message still wins, and is shown beside the
  list.
- Picking Subtle, or opening it for a subtle emote, swaps the channel list for the target list (see
  `Content.Server/_WG/Subtle`): Subtle, Subtler for the tiles around or the same tile, then under a "People in view"
  heading a Subtler for each person, or a line saying nobody is, and a way back to the channels. The composer asks the
  server who is in view when it opens, every three seconds after that, and on Refresh. A subtle draft is kept aside
  (`ChatUIController.WgSubtleDraft`), never in the chat box, where it could go out on another channel.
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
one. More than twelve rows of radio start another column. The list opens beside the chat window so it covers none of
the chat: left of it, or right of it when the left has no room, with its foot level with the button. With no room
either side it opens below the button, or above it, and it is always moved as far as it takes to stay on the screen
(`ChannelSelectorButton.WgPopupOrigin`).

`WGChatChannelOrder` (Shared) is the one order for this list and the composer's: it turns the usable channels and
radio channels into rows with a column and group. The upstream `ChannelSelectorOrder` is still what the cycle-channel
keys step through.

Picking a radio channel keeps Radio on it (`ChannelSelectorButton.WgSelectedRadio`), so messages go out with its key
until another channel is chosen. When a typed prefix sends a message somewhere other than the selected channel, the
button shows "→ channel" with a tooltip saying so.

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

### Client

- [`Content.Client/_WG/ChatInput/ChannelSelectorButton.Counter.cs`](../../../Content.Client/_WG/ChatInput/ChannelSelectorButton.Counter.cs)
- [`Content.Client/_WG/ChatInput/ChannelSelectorButton.Radio.cs`](../../../Content.Client/_WG/ChatInput/ChannelSelectorButton.Radio.cs)
- [`Content.Client/_WG/ChatInput/ChannelSelectorPopup.Columns.cs`](../../../Content.Client/_WG/ChatInput/ChannelSelectorPopup.Columns.cs)
- [`Content.Client/_WG/ChatInput/ChatInputBox.Extras.cs`](../../../Content.Client/_WG/ChatInput/ChatInputBox.Extras.cs)
- [`Content.Client/_WG/ChatInput/ChatUIController.ChatInput.cs`](../../../Content.Client/_WG/ChatInput/ChatUIController.ChatInput.cs)
- [`Content.Client/_WG/ChatInput/ChatUIController.Radio.cs`](../../../Content.Client/_WG/ChatInput/ChatUIController.Radio.cs)
- [`Content.Client/_WG/ChatInput/WGChatComposeWindow.cs`](../../../Content.Client/_WG/ChatInput/WGChatComposeWindow.cs)
- [`Content.Client/_WG/ChatInput/WGChatHelpPopup.cs`](../../../Content.Client/_WG/ChatInput/WGChatHelpPopup.cs)
- [`Content.Client/_WG/ChatInput/WGChatInputEdit.cs`](../../../Content.Client/_WG/ChatInput/WGChatInputEdit.cs)
- [`Content.Client/_WG/ChatInput/WGChatPreview.cs`](../../../Content.Client/_WG/ChatInput/WGChatPreview.cs)
- [`Content.Client/_WG/ChatInput/WGChatRefusedSystem.cs`](../../../Content.Client/_WG/ChatInput/WGChatRefusedSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/ChatInput/WGChannelSelectorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/ChatInput/WGChannelSelectorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/ChatInput/WGChatInputTest.cs`](../../../Content.IntegrationTests/Tests/_WG/ChatInput/WGChatInputTest.cs)

### Unit tests

- [`Content.Tests/_WG/ChatInput/WGChatChannelOrderTest.cs`](../../../Content.Tests/_WG/ChatInput/WGChatChannelOrderTest.cs)
- [`Content.Tests/_WG/ChatInput/WGChatFlashTest.cs`](../../../Content.Tests/_WG/ChatInput/WGChatFlashTest.cs)
- [`Content.Tests/_WG/ChatInput/WGChatFormatEditTest.cs`](../../../Content.Tests/_WG/ChatInput/WGChatFormatEditTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/ChatInput/chat-input.ftl`](../../../Resources/Locale/en-US/_WG/ChatInput/chat-input.ftl)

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
  - the list is as tall as its channels and opens beside the chat window, not over it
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
  - was input.Text.Length
  - Escape keeps the draft unless the player asked for it cleared
- [`Content.Server/Chat/Managers/ChatManager.cs`](../../Chat/Managers/ChatManager.cs): the sender's client puts the text back
- [`Content.Server/Chat/Managers/ChatManager.RateLimit.cs`](../../Chat/Managers/ChatManager.RateLimit.cs): the sender's client is told, so it puts the text back
- [`Content.Server/Chat/Managers/IChatManager.cs`](../../Chat/Managers/IChatManager.cs): tells the sender's client its message was refused
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs): the sender's client puts the text back
- [`Content.Shared/Input/ContentKeyFunctions.cs`](../../../Content.Shared/Input/ContentKeyFunctions.cs): Shift+Enter starts a new line in the chat input
- [`Resources/keybinds.yml`](../../../Resources/keybinds.yml): Shift+Enter starts a new line in the chat input

<!-- WOLFGATE-GENERATED END -->
