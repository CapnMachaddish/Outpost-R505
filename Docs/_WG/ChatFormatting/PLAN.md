# Styled chat: implementation plan for color and gradients

The composer tools, effects and voice color were added to the same pull request afterward; `DESIGN.md` covers them.

**Goal:** typed color and gradients work in every in-character channel, and each listener decides whether to see them.

**Architecture:** tags come off as a message enters chat and become one color per character, held beside the words.
Each listener's version of the words is matched back to those colors as its line is wrapped, and goes out as one
`[wgstyle]` tag with the words whole inside it. The client draws that tag with a font wrapper.

**Spec:** [DESIGN.md](DESIGN.md). `AGENTS.md` applies throughout.

## Constraints

- Tests are written here and run by CI. Nothing is run on the owner's PC beyond `modules.py` and a scratch check of the
  pure code. The client sandbox check is CI's `InternetSoundSandboxTest`.
- Shared and client code: no `stackalloc`, no `ConditionalWeakTable`, no collection expression into `List<T>`.
- No DB tooling is run, so the migration is written by hand from the latest one.

## Review focus

1. A muffled or scrambled line with emphasis and color inside each other must still parse as markup.
2. A send inside a send (handheld radio, telephone, auto-emote) must not take or lose the outer line's colors.
3. Letters outside the basic plane (emoji) must not shift the colors after them.
4. A 5000-character message colored letter by letter must not stall the tick or send an outsized packet.
5. A `[` message that is not a style tag must still go to OOC.

## Tasks

### 1. Style model, parser, alignment, wire format

`Content.Shared/_WG/ChatFormatting/`: `WGStyledText.cs`, `WGChatStyle.cs`, `WGChatStyleWire.cs`, `WGChatContrast.cs`,
`WGChatStyleCVars.cs`; `WGChatEmphasis.cs` gains the styled overload. Tests in `Content.Tests/_WG/ChatFormatting`.

- `WGStyledText(string Text, int[]? Colors)`: one `0xRRGGBB` per char, `-1` for none; `Colors` null when nothing is
  styled. `Slice(int start, int length)`, `AlignTo(string text)`.
- `WGChatStyle.Parse(string typed) -> WGStyledText`, `LeadingTags(string typed) -> int` (length of the style tags at
  the start), `HasTags(string typed) -> bool`.
- `WGChatStyleWire.Encode(int[] colors, int start, int length) -> string`, `Decode(string) -> int[]`,
  `Strip(string markup) -> string`. Runs are `length`, `length:rrggbb` or `length:rrggbb:rrggbb`, joined by commas.
- `WGChatEmphasis.Safe(WGStyledText words, bool italic = false) -> string`.
- `WGChatContrast.Brighten(Color color, Color background, float ratio = 4.5f) -> Color`.

### 2. Server: hold the style and put it back

`Content.Server/_WG/ChatFormatting/ChatSystem.Style.cs`:

- `WgBeginStyle(EntityUid source, ref string message, ICommonSession? player, bool hideLog = false) -> WGStyleScope`
  (disposable; scopes nest), `WgNoStyle(EntityUid source)`, `WgRepeatStyle(EntityUid speaker, EntityUid from, string message)`.
- `WgStyledSpeech(EntityUid source, string words, bool italic = false) -> string`, `WgRebaseStyle(EntityUid source, string words)`,
  `WgStyleFor(EntityUid source, string words) -> WGStyledText`.

Marked hooks in `ChatSystem`, `RadioSystem`, `RadioDeviceSystem`, `TelephoneSystem`; plain edits in `EmoteSpeech` and
`Subtle`. Integration tests in `ChatStyleTest`, and the color cases of `ChatSpeechEscapeTest` change.

### 3. Client: draw it

`Content.Client/_WG/ChatFormatting/WGStyleTag.cs` (tag and font wrapper), `WGChatFontTags`, `SpeechBubble`,
`ChatLogSaver`, `WGDrugChatSystem`, `WGChatPreview`, the `[` fix in `ChatUIController.SplitInputContents`, two options in
the Chat tab, and the help text.

### 4. Staff block

Column `player.chat_style_blocked`, migration `WolfgateChatStyleBlock` for both databases,
`ServerDbBase/Manager.ChatStyle.cs`, `WGChatStyleBlockSystem` (loads on connect), command `chatstyleblock`.

### 5. Docs and pull request

README overview, `modules.py --write`, `--check`, `--pr-check origin/main`, then a pull request with a changelog.
