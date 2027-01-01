# NanoChat

A PDA messenger, ported from Delta-V, that players see as **ColoTalk** (the code keeps the NanoChat name). Every PDA
gets the app; every ID card has a four-digit number
(`NanoChatCardComponent`) and carries its contacts and messages, so whoever holds the card reads them. A player starts a
chat by typing a number or picking one from the public directory, and gets a PDA notification for each message unless
notifications or that chat are muted. The directory lists every card whose holder ticks "List my number" on it (on by
default), and every open directory refreshes when someone ticks or unticks it. Every message is in the admin log.

**Alert.** Along with the ringtone, which everyone near hears alike, a message plays a sound to the player carrying the PDA
(`NanoChatAlertEvent`, `NanoChatAlertSystem`). It follows the same mutes, and the Audio options set how loud it is
(`wg.nanochat.alert_volume`, half by default; 0 plays nothing).

**Numbers stay with the character.** A character's first spawn claims a free number, saved in
`wolfgate_nano_chat_number` (`ServerDbBase.NanoChat.cs`); every later spawn puts it on that character's ID card, so
contacts keep working from round to round. Cards that belong to no character get a random number no character owns.

**Signal.** A message rides the Common channel like a headset: it needs a powered telecom server on the sender's map, or
a working mass transceiver on a planet (PlanetComms), and the receiving PDA must hear Common there. Jammers and dark
worlds block it through the usual radio send and receive events. A message that reaches nobody shows as not delivered.

Changes from Delta-V: no same-map rule (Wolfgate's radio has none), planet comms count as signal, a one-second limit
between messages from one sender, 100 messages kept per chat, only the open chat is sent to the client, and the app
updates only while someone is looking at it. The log probe scan, AI support and the chat keybinds are left out.
Microwaving a card still scrambles or wipes its messages.

**Ghosts.** A delivered message also goes to every ghost's chat on the radio channel, naming both sides, with a
follow link to the sender. The lock button by the message box sends subtle: ghosts don't see it, admin ghosts still do,
marked subtle, and the admin log tags it. Both ends show a subtle message in purple. Undelivered messages reach no one.

**Groups** (`NanoChatGroupSystem`). A room is made from the group button with a name and any of the maker's contacts
(20 members at most). Its owner adds contacts, kicks members and renames it from the members window; anyone can leave,
and when the owner leaves the next member takes over, while the last one out ends the room. Each employed character is
also put in their company's group, synced every 5 seconds from the character's company: it follows joins, leaves and
renames, can be muted but not left. Groups use chat ids from 10000 up in the card's own chat list; members are card
numbers, a joining card gets the last 100 messages, and group messages name their sender. Groups last for the round.

**Effects and intoxication.** The picker by the message box sends the next message Loud, Whisper, Shake, Wave or
Rainbow (`NanoChatEffect`; the last three are drawn by `NanoChatEffectText` and hold still under reduced motion).
`NanoChatTypingSystem` changes what an intoxicated sender types: drink and heavy WolfChem highs add typos, and heavy
stimulants and opioids rush or trail the text as in speech. A reader who is high sees bubbles through
`WGDrugChatSystem.DistortMarkup`, as they see chat.

**Cyborgs.** A cyborg's built-in PDA (see the Cyborgs module) has no card in its ID slot; its NanoChat reads the ID
card the cyborg was issued, held, stowed in a module or kept in its chassis (`NanoChatSystem.GetPda`/`TryGetCard`).
A cyborg that spawns into a job keeps its character's number like anyone else.

Entry points: `NanoChatCartridgeSystem` (the app, sending and delivery), `NanoChatSystem` (numbers, saved numbers,
which PDA holds a card, microwaving), `NanoChatGroupSystem` (rooms and company groups) and `SharedNanoChatSystem` (every change to a card), with the client
`NanoChatUiFragment`.

Ported code is AGPL-3.0 from Delta-V (`Content.*/_DV/NanoChat`, `_DV/CartridgeLoader/Cartridges/NanoChat*`). Icon
sources and licences are in `Resources/Textures/_WG/NanoChat/Icons/ATTRIBUTION.txt`.

ColoTalk has an emoji picker of 24 pictographs next to its input (#982). Every font a markup font tag picks gets the
shipped `NotoEmoji.ttf` as a fallback (client `WGEmojiFontSystem`), so ColoTalk bubbles, and ColoTalk messages copied
into game chat, show their emoji. LOOC and OOC take emoji too: the chat input shows the same picker button while the
message goes to either (by the selector or a prefix), and the server wraps their emoji in a font tag so they draw.
`WGEmojiFilter` strips them from IC speech, radio, emotes, dead chat and staff and mentor chat, while older symbols such as
♥ and ★ stay.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/NanoChat/NanoChatCartridgeComponent.cs`](NanoChatCartridgeComponent.cs)
- [`Content.Server/_WG/NanoChat/NanoChatCartridgeSystem.cs`](NanoChatCartridgeSystem.cs)
- [`Content.Server/_WG/NanoChat/NanoChatGroupSystem.cs`](NanoChatGroupSystem.cs)
- [`Content.Server/_WG/NanoChat/NanoChatSystem.cs`](NanoChatSystem.cs)
- [`Content.Server/_WG/NanoChat/NanoChatTypingSystem.cs`](NanoChatTypingSystem.cs)
- [`Content.Server/_WG/NanoChat/ServerDbBase.NanoChat.cs`](ServerDbBase.NanoChat.cs)
- [`Content.Server/_WG/NanoChat/ServerDbManager.NanoChat.cs`](ServerDbManager.NanoChat.cs)
- [`Content.Server/_WG/NanoChat/WGEmojiFilter.cs`](WGEmojiFilter.cs)

### Shared

- [`Content.Shared/_WG/NanoChat/NanoChatAlertEvent.cs`](../../../Content.Shared/_WG/NanoChat/NanoChatAlertEvent.cs)
- [`Content.Shared/_WG/NanoChat/NanoChatCardComponent.cs`](../../../Content.Shared/_WG/NanoChat/NanoChatCardComponent.cs)
- [`Content.Shared/_WG/NanoChat/NanoChatCVars.cs`](../../../Content.Shared/_WG/NanoChat/NanoChatCVars.cs)
- [`Content.Shared/_WG/NanoChat/NanoChatUiMessageEvent.cs`](../../../Content.Shared/_WG/NanoChat/NanoChatUiMessageEvent.cs)
- [`Content.Shared/_WG/NanoChat/NanoChatUiState.cs`](../../../Content.Shared/_WG/NanoChat/NanoChatUiState.cs)
- [`Content.Shared/_WG/NanoChat/SharedNanoChatSystem.cs`](../../../Content.Shared/_WG/NanoChat/SharedNanoChatSystem.cs)

### Client

- [`Content.Client/_WG/NanoChat/EditChatPopup.xaml`](../../../Content.Client/_WG/NanoChat/EditChatPopup.xaml)
- [`Content.Client/_WG/NanoChat/EditChatPopup.xaml.cs`](../../../Content.Client/_WG/NanoChat/EditChatPopup.xaml.cs)
- [`Content.Client/_WG/NanoChat/GroupMembersPopup.xaml`](../../../Content.Client/_WG/NanoChat/GroupMembersPopup.xaml)
- [`Content.Client/_WG/NanoChat/GroupMembersPopup.xaml.cs`](../../../Content.Client/_WG/NanoChat/GroupMembersPopup.xaml.cs)
- [`Content.Client/_WG/NanoChat/NanoChatAlertSystem.cs`](../../../Content.Client/_WG/NanoChat/NanoChatAlertSystem.cs)
- [`Content.Client/_WG/NanoChat/NanoChatEffectText.cs`](../../../Content.Client/_WG/NanoChat/NanoChatEffectText.cs)
- [`Content.Client/_WG/NanoChat/NanoChatEntry.xaml`](../../../Content.Client/_WG/NanoChat/NanoChatEntry.xaml)
- [`Content.Client/_WG/NanoChat/NanoChatEntry.xaml.cs`](../../../Content.Client/_WG/NanoChat/NanoChatEntry.xaml.cs)
- [`Content.Client/_WG/NanoChat/NanoChatLookupView.xaml`](../../../Content.Client/_WG/NanoChat/NanoChatLookupView.xaml)
- [`Content.Client/_WG/NanoChat/NanoChatLookupView.xaml.cs`](../../../Content.Client/_WG/NanoChat/NanoChatLookupView.xaml.cs)
- [`Content.Client/_WG/NanoChat/NanoChatMessageBubble.xaml`](../../../Content.Client/_WG/NanoChat/NanoChatMessageBubble.xaml)
- [`Content.Client/_WG/NanoChat/NanoChatMessageBubble.xaml.cs`](../../../Content.Client/_WG/NanoChat/NanoChatMessageBubble.xaml.cs)
- [`Content.Client/_WG/NanoChat/NanoChatSystem.cs`](../../../Content.Client/_WG/NanoChat/NanoChatSystem.cs)
- [`Content.Client/_WG/NanoChat/NanoChatUi.cs`](../../../Content.Client/_WG/NanoChat/NanoChatUi.cs)
- [`Content.Client/_WG/NanoChat/NanoChatUiFragment.xaml`](../../../Content.Client/_WG/NanoChat/NanoChatUiFragment.xaml)
- [`Content.Client/_WG/NanoChat/NanoChatUiFragment.xaml.cs`](../../../Content.Client/_WG/NanoChat/NanoChatUiFragment.xaml.cs)
- [`Content.Client/_WG/NanoChat/NewChatPopup.xaml`](../../../Content.Client/_WG/NanoChat/NewChatPopup.xaml)
- [`Content.Client/_WG/NanoChat/NewChatPopup.xaml.cs`](../../../Content.Client/_WG/NanoChat/NewChatPopup.xaml.cs)
- [`Content.Client/_WG/NanoChat/NewGroupPopup.xaml`](../../../Content.Client/_WG/NanoChat/NewGroupPopup.xaml)
- [`Content.Client/_WG/NanoChat/NewGroupPopup.xaml.cs`](../../../Content.Client/_WG/NanoChat/NewGroupPopup.xaml.cs)
- [`Content.Client/_WG/NanoChat/WGEmojiFontSystem.cs`](../../../Content.Client/_WG/NanoChat/WGEmojiFontSystem.cs)
- [`Content.Client/_WG/NanoChat/WGEmojiPicker.cs`](../../../Content.Client/_WG/NanoChat/WGEmojiPicker.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/NanoChat/NanoChatAlertTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NanoChat/NanoChatAlertTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NanoChat/NanoChatEffectTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NanoChat/NanoChatEffectTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NanoChat/NanoChatGroupTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NanoChat/NanoChatGroupTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NanoChat/NanoChatReopenTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NanoChat/NanoChatReopenTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NanoChat/NanoChatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NanoChat/NanoChatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NanoChat/WGChatEmojiTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NanoChat/WGChatEmojiTest.cs)
- [`Content.IntegrationTests/Tests/_WG/NanoChat/WGEmojiFontTest.cs`](../../../Content.IntegrationTests/Tests/_WG/NanoChat/WGEmojiFontTest.cs)

### Unit tests

- [`Content.Tests/_WG/NanoChat/WGEmojiFilterTest.cs`](../../../Content.Tests/_WG/NanoChat/WGEmojiFilterTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/NanoChat/cartridge.yml`](../../../Resources/Prototypes/_WG/NanoChat/cartridge.yml)

### Localization

- [`Resources/Locale/en-US/_WG/NanoChat/nanochat.ftl`](../../../Resources/Locale/en-US/_WG/NanoChat/nanochat.ftl)

### Textures

- [`Resources/Textures/_WG/NanoChat/cartridge.rsi/`](../../../Resources/Textures/_WG/NanoChat/cartridge.rsi/)
- [`Resources/Textures/_WG/NanoChat/Icons/ATTRIBUTION.txt`](../../../Resources/Textures/_WG/NanoChat/Icons/ATTRIBUTION.txt)
- [`Resources/Textures/_WG/NanoChat/Icons/bell.svg.png`](../../../Resources/Textures/_WG/NanoChat/Icons/bell.svg.png)
- [`Resources/Textures/_WG/NanoChat/Icons/bell_muted.png`](../../../Resources/Textures/_WG/NanoChat/Icons/bell_muted.png)
- [`Resources/Textures/_WG/NanoChat/Icons/colotalk_logo.png`](../../../Resources/Textures/_WG/NanoChat/Icons/colotalk_logo.png)
- [`Resources/Textures/_WG/NanoChat/Icons/edit.svg.png`](../../../Resources/Textures/_WG/NanoChat/Icons/edit.svg.png)
- [`Resources/Textures/_WG/NanoChat/program_icon.rsi/`](../../../Resources/Textures/_WG/NanoChat/program_icon.rsi/)

## Non-modular edits

- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - each character's number
  - a number belongs to one character, gone with it
  - the NanoChat number a character keeps from round to round
- [`Content.Server/Chat/Managers/ChatManager.cs`](../../Chat/Managers/ChatManager.cs)
  - OOC shows emoji
  - emoji are for ColoTalk, OOC and LOOC
- [`Content.Server/Chat/Systems/ChatSystem.cs`](../../Chat/Systems/ChatSystem.cs)
  - emoji are for ColoTalk, OOC and LOOC
  - LOOC sent on to dead chat loses its emoji
  - LOOC shows emoji
- [`Content.Server/PDA/PdaSystem.cs`](../../PDA/PdaSystem.cs): emoji in a quoted ColoTalk message draw in the emoji font, not as missing glyphs
- [`Resources/Prototypes/Entities/Objects/Misc/identification_cards.yml`](../../../Resources/Prototypes/Entities/Objects/Misc/identification_cards.yml): the card holds its NanoChat number and messages

<!-- WOLFGATE-GENERATED END -->
