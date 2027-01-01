# TitleScreen

The lobby's title screen and the game window's title.

- **Window title**: the server's name without its hub tags (`[EN][MRP]...`), then the shift:
  `Wolfgate — Shift #510 · 1h 19m · 75 Players · DEFCON 4`. Before the shift starts it reads `Lobby` in place of
  the shift number and clock. DEFCON shows only while it's turned on. `WGTitleScreenSystem` (server) sends the round
  ID, player count (without the join queue) and DEFCON level to each player on joining and to everyone when they
  change. The client `WGTitleScreenSystem` passes the details to `TitleWindowManager.SetDetails`.
- **Lobby title**: the same name without its hub tags (`WGServerName.Clean`). On a skin with the neon rule (Retro),
  Wolfgate's own name shows as a pixel wordmark instead (`WGTitleWordmark`): the splash logo's lettering on a 12 px
  grid, each letter one colour of the logo's spectrum under a near and far bloom, drawn at whole-pixel scales (3× at
  100% UI). Any other name, such as a test server's, and the Futurist skin keep the text title. `WGWordmarkLetters` has
  the letters' pixels, which are drawn one by one; `Tools/_WG/TitleScreen/wordmark.py` draws their bloom,
  `Resources/Textures/_WG/TitleScreen/wordmark_bloom.png`, in white so each letter tints its own.
- **Letter reactions**: every letter of the wordmark is a button, and there are ten things a click can do
  (`WGLetterReaction`): Hop, Dead Tube, Colour Swap, Knocked Loose, Sparks, Eight Keys, Relay, Split-Flap, One Gag Each
  and Pixel Scatter. Each visit to the lobby picks one at random from the pool, unless the panel has chosen one for
  everyone. `WGLetterPlay` and the classes in `WGLetterPlays.cs` work out where each letter is, without drawing it, so
  they can be tested; `WGTitleWordmark` draws it, and `WGWordmarkOverlay` takes over while letters move so the menu's
  edges don't cut them off. Letters fall onto, and send light along, the neon rule. Eight Keys plays
  `letter_note.wav` (made by `Tools/_WG/TitleScreen/letter_note.py`) at the interface volume. Under Reduced Motion the
  letters only brighten.
- **Letter controls**: `WGLetterSystem` serves `/symphony/lobby/letters` for the SSymphony panel's Lobby card, behind the
  admin API token. GET returns the settings and the reactions with their names. POST `{"trigger": "<id>"}` plays one on
  every title now, without sound; POST `{"press": {"letter": 0 to 7, "reaction": "<id>"}}` clicks one letter on every
  title, which is how the panel's live preview passes staff clicks on (10 a second at most, then 429); POST
  `{"settings": {"click": "random" or an id, "idle_rate", "reactions": {"<id>": bool}}}` changes only the fields sent.
  Clicks from the panel build on each other and clear 8 seconds after the last, or when the player clicks a letter.
  `reactions` is the pool the random ones come from. `idle_rate` (0 to 4, 0 by default) is how often a letter plays one
  of them by itself, 1 being about once a minute. The settings go to every client and are kept in
  `/symphony/lobby/letters.json` over a restart. Added in Symphony module version 24.
- **Test merges**: `WGTestMergePanel` sits at the foot of the lobby menu and lists the pull requests this build carries.
  It starts at the menu housing's left edge and runs about an inch (96 UI units) past the menu column, less when the
  character preview needs the room (`LobbyGui.SyncTestMergeWidth`). A long title is cut to the row and starts to
  scroll across as soon as the pointer is on the row (`WGMarqueeLabel`). That row glows round its edge and sounds as a
  menu entry does, its text unchanged (`WGMenuGlow.FollowRow`). Clicking a row turns its chevron (`WGChevron`), shows the whole title
  and folds open the pull request's "How to test" section. Two small icon buttons end each row, in the look of the chat
  input's: GitHub opens the pull request there, and the question mark opens `WGTestMergeWindow`, the whole description
  laid out from its Markdown (`WGMarkdown`). The list and descriptions come from the test merge stamp
  (`SymphonyTestMerges`), written by `Tools/_WG/Ci/test_merge.py` or by SSymphony's box build; a stamp without `body`
  shows a line saying the description isn't included. Descriptions are cut at 20,000 characters; a cut one is marked
  `truncated` in the stamp (or reaches the limit, from a writer that doesn't mark it), so a row whose notes were cut
  off says so rather than saying there are none. The panel is hidden on a build without test merges. This
  replaces the lobby's round info box. The game mode and its description still show in the in-game status tab.
- **Neon rule**: `WGNeonRule` draws the skin's title rule texture under the lobby title. Its colours drift along it
  (once every 30 seconds by default), it has a soft bloom, and it fades in from both ends, after Aphelion's neon title
  rail. On top of that it plays five effects (`WGNeonEffect`, timings in `WGNeonTimings`): a calibration sweep,
  a tube stutter (also once as the lobby opens) and registration ticks at random; a signal pulse from under the
  pointer when it comes onto the title block; and a charge when the player presses Join Round. Under Reduced Motion it
  holds still and plays nothing. The Futurist skin's rule is clear, so it draws nothing there.
- **Panel control**: `WGNeonRuleSystem` serves `/symphony/lobby/neon` for the SSymphony panel's Lobby card, behind the
  admin API token like the other lobby endpoints. GET returns the settings and the effects with their names. POST
  `{"trigger": "sweep|stutter|ticks|pulse|charge"}` plays one for every client now, enabled or not; POST
  `{"settings": {"drift", "drift_seconds", "glow", "random_rate", "effects": {"<id>": bool}}}` changes only the fields
  sent. Settings are clamped (drift 8 to 180 seconds, rate 0 to 4, where 0 stops the random effects), sent to every
  client and kept in `/symphony/lobby/neon.json` over a restart, written beside it first so a failed save leaves the
  last good one. Added in Symphony module version 23.
- **Text fields**: `WGTitleFieldSystem` serves `/symphony/lobby/fields`, behind the same token, for six text fields
  (`WGTitleFields`): `countdown` (with its copy in a narrow window's menu), `title` (the text title, not the wordmark),
  `namePlate` (name, balance, company and account savings), `stationTime`, `song` and `notice`. Each takes a font `size` (8 to
  48), a `color` (`#rrggbb`, the same on every skin), a `shadow` from 0 to 1 where it has one (countdown and name
  plate) and `shown`. Null is the skin's own value; `shown: false` hides a field, and `true` leaves the lobby's own
  rules in charge. GET lists the fields with ranges, defaults and values. POST `{"fields": {"<id>": {...}}}` sets the
  properties sent, and `{"reset": true}` or `{"reset": ["<id>"]}` clears fields; a body with both, an unknown id or a
  bad colour gets 400 and changes nothing. `actor` names the admin in the log. The values go to every client and are
  kept in `/symphony/lobby/fields.json`; a POST answers with `"saved": false` when they could not be written. A colour
  on the name plate leaves the company line's own colours as they are. `LobbyGui.ApplyFields` applies them: labels take font and colour overrides,
  and rich text, which has neither, gets a style rule and a recoloured message (`WGRichFieldText`). The name and the
  notice's text are the sized lines; the lines beside them keep their proportion. Menu buttons are not fields. Added
  in Symphony module version 29.
- **Glow**: the test merge box and its heading have a faint glow that swells every 5 seconds. The menu entry under the
  pointer glows in its hover colour and breathes every 2.6 seconds (`WGMenuGlow`, a light behind the entries, so the
  buttons themselves are unchanged). Both are drawn by `WGGlow`, and hold steady under Reduced Motion.
- **Menu housing**: the title, the main actions and the menu entries sit in one panel (`LobbyHousing`, the skin's
  window panel at the chat dock's opacity), after Aphelion's lobby nav panel. The active crews and the test merges sit
  outside it. The title is centred over the neon rule under it. The round start
  countdown sits centred above the character preview in bright 22 point text, on a soft shadow darker than the nameplate's (`WGSoftShadow`, which draws
  nothing while the countdown is blank). On a window too narrow for the character column, a copy shows under the
  title instead.

Rollback: left alone. `/symphony/lobby/fields.json` and `neon.json` are server settings in user data, not in the
database, and nothing in them belongs to a player.

The module also owns the capitalization of the menus reached from the title screen: the lobby, the Options window and
the Character Creator. Their strings follow the rules in
[Wolfgate Guidelines](../../../Wolfgate%20Guidelines.md#player-facing-text).

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/TitleScreen/WGLetterSystem.cs`](WGLetterSystem.cs)
- [`Content.Server/_WG/TitleScreen/WGNeonRuleSystem.cs`](WGNeonRuleSystem.cs)
- [`Content.Server/_WG/TitleScreen/WGSafeFile.cs`](WGSafeFile.cs)
- [`Content.Server/_WG/TitleScreen/WGTitleFieldSystem.cs`](WGTitleFieldSystem.cs)
- [`Content.Server/_WG/TitleScreen/WGTitleScreenSystem.cs`](WGTitleScreenSystem.cs)

### Shared

- [`Content.Shared/_WG/TitleScreen/WGLetterSettings.cs`](../../../Content.Shared/_WG/TitleScreen/WGLetterSettings.cs)
- [`Content.Shared/_WG/TitleScreen/WGMarkdown.cs`](../../../Content.Shared/_WG/TitleScreen/WGMarkdown.cs)
- [`Content.Shared/_WG/TitleScreen/WGNeonSettings.cs`](../../../Content.Shared/_WG/TitleScreen/WGNeonSettings.cs)
- [`Content.Shared/_WG/TitleScreen/WGServerName.cs`](../../../Content.Shared/_WG/TitleScreen/WGServerName.cs)
- [`Content.Shared/_WG/TitleScreen/WGTitleFields.cs`](../../../Content.Shared/_WG/TitleScreen/WGTitleFields.cs)
- [`Content.Shared/_WG/TitleScreen/WGTitleScreenEvents.cs`](../../../Content.Shared/_WG/TitleScreen/WGTitleScreenEvents.cs)

### Client

- [`Content.Client/_WG/TitleScreen/LobbyCharacterPreviewPanel.TitleScreen.cs`](../../../Content.Client/_WG/TitleScreen/LobbyCharacterPreviewPanel.TitleScreen.cs)
- [`Content.Client/_WG/TitleScreen/LobbyGui.TitleFields.cs`](../../../Content.Client/_WG/TitleScreen/LobbyGui.TitleFields.cs)
- [`Content.Client/_WG/TitleScreen/LobbyGui.TitleScreen.cs`](../../../Content.Client/_WG/TitleScreen/LobbyGui.TitleScreen.cs)
- [`Content.Client/_WG/TitleScreen/TitleWindowManager.Status.cs`](../../../Content.Client/_WG/TitleScreen/TitleWindowManager.Status.cs)
- [`Content.Client/_WG/TitleScreen/WGChevron.cs`](../../../Content.Client/_WG/TitleScreen/WGChevron.cs)
- [`Content.Client/_WG/TitleScreen/WGGlow.cs`](../../../Content.Client/_WG/TitleScreen/WGGlow.cs)
- [`Content.Client/_WG/TitleScreen/WGLetterPlay.cs`](../../../Content.Client/_WG/TitleScreen/WGLetterPlay.cs)
- [`Content.Client/_WG/TitleScreen/WGLetterPlays.cs`](../../../Content.Client/_WG/TitleScreen/WGLetterPlays.cs)
- [`Content.Client/_WG/TitleScreen/WGMarqueeLabel.cs`](../../../Content.Client/_WG/TitleScreen/WGMarqueeLabel.cs)
- [`Content.Client/_WG/TitleScreen/WGMenuGlow.cs`](../../../Content.Client/_WG/TitleScreen/WGMenuGlow.cs)
- [`Content.Client/_WG/TitleScreen/WGNeonRule.cs`](../../../Content.Client/_WG/TitleScreen/WGNeonRule.cs)
- [`Content.Client/_WG/TitleScreen/WGRichFieldText.cs`](../../../Content.Client/_WG/TitleScreen/WGRichFieldText.cs)
- [`Content.Client/_WG/TitleScreen/WGTestMergePanel.cs`](../../../Content.Client/_WG/TitleScreen/WGTestMergePanel.cs)
- [`Content.Client/_WG/TitleScreen/WGTestMergeWindow.cs`](../../../Content.Client/_WG/TitleScreen/WGTestMergeWindow.cs)
- [`Content.Client/_WG/TitleScreen/WGTitleScreenSystem.cs`](../../../Content.Client/_WG/TitleScreen/WGTitleScreenSystem.cs)
- [`Content.Client/_WG/TitleScreen/WGTitleWordmark.cs`](../../../Content.Client/_WG/TitleScreen/WGTitleWordmark.cs)
- [`Content.Client/_WG/TitleScreen/WGWordmarkLetters.cs`](../../../Content.Client/_WG/TitleScreen/WGWordmarkLetters.cs)
- [`Content.Client/_WG/TitleScreen/WGWordmarkOverlay.cs`](../../../Content.Client/_WG/TitleScreen/WGWordmarkOverlay.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/TitleScreen/WGTitleFieldsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/TitleScreen/WGTitleFieldsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/TitleScreen/WGTitleScreenTest.cs`](../../../Content.IntegrationTests/Tests/_WG/TitleScreen/WGTitleScreenTest.cs)

### Unit tests

- [`Content.Tests/_WG/TitleScreen/WGGlowTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGGlowTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGLetterPlayTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGLetterPlayTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGLetterReactionsTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGLetterReactionsTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGMarkdownTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGMarkdownTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGNeonTimingsTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGNeonTimingsTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGSafeFileTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGSafeFileTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGServerNameTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGServerNameTest.cs)
- [`Content.Tests/_WG/TitleScreen/WGWordmarkLettersTest.cs`](../../../Content.Tests/_WG/TitleScreen/WGWordmarkLettersTest.cs)

### Localization

- [`Resources/Locale/en-US/_WG/TitleScreen/title-screen.ftl`](../../../Resources/Locale/en-US/_WG/TitleScreen/title-screen.ftl)
- [`Resources/Locale/en-US/_WG/TitleScreen/trait-buttons.ftl`](../../../Resources/Locale/en-US/_WG/TitleScreen/trait-buttons.ftl)

### Textures

- [`Resources/Textures/_WG/TitleScreen/attributions.yml`](../../../Resources/Textures/_WG/TitleScreen/attributions.yml)
- [`Resources/Textures/_WG/TitleScreen/wordmark_bloom.png`](../../../Resources/Textures/_WG/TitleScreen/wordmark_bloom.png)
- [`Resources/Textures/_WG/TitleScreen/wordmark_bloom.png.yml`](../../../Resources/Textures/_WG/TitleScreen/wordmark_bloom.png.yml)

### Audio

- [`Resources/Audio/_WG/TitleScreen/attributions.yml`](../../../Resources/Audio/_WG/TitleScreen/attributions.yml)
- [`Resources/Audio/_WG/TitleScreen/letter_note.wav`](../../../Resources/Audio/_WG/TitleScreen/letter_note.wav)

### Tools

- [`Tools/_WG/TitleScreen/letter_note.py`](../../../Tools/_WG/TitleScreen/letter_note.py)
- [`Tools/_WG/TitleScreen/wordmark.py`](../../../Tools/_WG/TitleScreen/wordmark.py)

## Non-modular edits

- [`Content.Client/GameTicking/Managers/TitleWindowManager.cs`](../../../Content.Client/GameTicking/Managers/TitleWindowManager.cs): the name once, without hub tags, then the shift details
- [`Content.Client/Lobby/LobbyState.cs`](../../../Content.Client/Lobby/LobbyState.cs)
  - hub tags left off; the title may draw as the pixel wordmark
  - closes the tag cleanup
- [`Content.Client/Lobby/UI/LobbyGui.xaml`](../../../Content.Client/Lobby/UI/LobbyGui.xaml)
  - titleScreen and wgcp namespaces for the neon rule, the test merge panel and the countdown's shadow
  - the title and main actions join the menu entries in the page, so one housing holds all three
  - the housing round the title and menu, after Aphelion's lobby panel; the test merges below share its left edge
  - the light behind the menu entry under the pointer
  - the pixel wordmark, which stands in for the text title on skins that have it
  - the title sits centred over its neon rule
  - the spectrum rule under the title drifts, glows and plays its effects
  - the round start countdown moved above the character preview; this copy shows only while that column is hidden
  - closes the housing
  - the crews line up with the menu text inside the housing
  - the round info gives way to the test merge panel; the shift details are in the window title
  - test merges under the menu, from its housing's left edge to past its right one
  - the round start countdown, centred over the character on a shadow as dark as its title screen field says
  - the title's letters while they move, clear of the menu's edges
- [`Content.Client/Lobby/UI/LobbyGui.xaml.cs`](../../../Content.Client/Lobby/UI/LobbyGui.xaml.cs): the title's neon rule answers Join Round
- [`Content.Client/Lobby/UI/Roles/TraitExpandCollapseButtons.cs`](../../../Content.Client/Lobby/UI/Roles/TraitExpandCollapseButtons.cs): hard-coded label moved to Fluent
- [`Resources/Locale/en-US/_Common/consent.ftl`](../../../Resources/Locale/en-US/_Common/consent.ftl): title case
- [`Resources/Locale/en-US/_DV/escape-menu/options-menu.ftl`](../../../Resources/Locale/en-US/_DV/escape-menu/options-menu.ftl): title case
- [`Resources/Locale/en-US/_EinsteinEngines/language/language-menu.ftl`](../../../Resources/Locale/en-US/_EinsteinEngines/language/language-menu.ftl): title case
- [`Resources/Locale/en-US/_FarHorizons/escape-menu/options-menu.ftl`](../../../Resources/Locale/en-US/_FarHorizons/escape-menu/options-menu.ftl): title case
- [`Resources/Locale/en-US/_Mono/escape-menu/ui/options-menu.ftl`](../../../Resources/Locale/en-US/_Mono/escape-menu/ui/options-menu.ftl): title case
- [`Resources/Locale/en-US/_NF/escape-menu/ui/options-menu.ftl`](../../../Resources/Locale/en-US/_NF/escape-menu/ui/options-menu.ftl): title case
- [`Resources/Locale/en-US/_white/escape-menu/options-menu.ftl`](../../../Resources/Locale/en-US/_white/escape-menu/options-menu.ftl): title case
- [`Resources/Locale/en-US/escape-menu/ui/options-menu.ftl`](../../../Resources/Locale/en-US/escape-menu/ui/options-menu.ftl): title case
- [`Resources/Locale/en-US/job/role-requirements.ftl`](../../../Resources/Locale/en-US/job/role-requirements.ftl): title case
- [`Resources/Locale/en-US/preferences/loadouts.ftl`](../../../Resources/Locale/en-US/preferences/loadouts.ftl): title case
- [`Resources/Locale/en-US/preferences/ui/character-setup-gui.ftl`](../../../Resources/Locale/en-US/preferences/ui/character-setup-gui.ftl): title case
- [`Resources/Locale/en-US/preferences/ui/humanoid-profile-editor.ftl`](../../../Resources/Locale/en-US/preferences/ui/humanoid-profile-editor.ftl): title case
- [`Resources/Locale/en-US/voting/ui/vote-call-menu-button.ftl`](../../../Resources/Locale/en-US/voting/ui/vote-call-menu-button.ftl): title case

<!-- WOLFGATE-GENERATED END -->
