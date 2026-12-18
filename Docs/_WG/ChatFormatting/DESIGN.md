# Styled chat: design

Colored, gradient and animated text in in-character chat, for everyone. Read `AGENTS.md` first. This extends the
`ChatFormatting` module; its README describes the emphasis and escaping this builds on.

## Why

Chat Update 1 (#917) escaped everything players type, because any tag they typed was drawn for every listener: fake
admin lines, giant fonts, icons, links. Colored speech went with it. A player who sings lyrics in hand-picked colors,
timed to music they perform, asked for it back. They also named what was wrong with the old version, and those
complaints are part of this work:

- a message that starts with `[` goes to OOC, so one slip puts lyrics in global chat;
- handheld radios print the tags instead of the color;
- some readers find colored text hard to read;
- others spam it without care.

Before #917 color only worked in plain speech. Whispers and emotes stripped it, radio printed it, and accents rewrote
the tags themselves.

## Goals

- Typed color works in speech, whispers, emotes, subtle and AGS emotes, radio and collective minds.
- `[color=...]` keeps its old syntax, so tools that write it keep working.
- A gradient or an animation takes one tag, not one per letter.
- The composer can do all of it, so nobody needs an outside tool.
- Every listener decides how much styling they see.
- Everything #917 blocked stays blocked.

## Non-goals

- OOC, LOOC, subtle OOC, dead, admin and event chat, announcements, NanoChat and xeno hive chat. They stay as they are.
- Typed fonts, sizes, icons or links.
- Paid or exclusive access.

## What would make this a failure

- A listener who turns styling off still sees any of it.
- Styling breaks something that reads chat: filters, codewords, accents, language scrambling, voices, drug effects.
- Styling lets someone pass a line off as another channel, an admin or another speaker. Names, verbs, channel labels
  and quotation marks are never styled, and a styled message can't start what looks like a new chat line (see Abuse).
- Styling gives away a speaker whose voice or identity is hidden.

## What players type

| Tag | Result |
|---|---|
| `[color=red]`, `[color=#ff8800]` | One color. Names and hex, as before. |
| `[gradient=#ff0000,#0000ff]` | Blends across the letters inside. Two to eight colors. |
| `[rainbow]` | A drifting rainbow. |
| `[shake]`, `[wave]` | The letters move. |
| `[scramble]` | A few letters at a time flicker to others and back; the words stay readable. |

- Every tag closes with its name, like `[/color]`. One left open runs to the end of the message. A close tag with
  nothing to close is dropped.
- Tags nest. The innermost color wins; one color and one motion can apply together.
- `+bold+`, `|italic|` and `^small^` work inside and around them.
- Colors are always opaque, so text can't be hidden.
- A backslash before `[` makes a tag plain text. Anything else in brackets is treated as it is today: shown as typed in
  speech, stripped from whispers and emotes.
- Tag characters count toward the message length, as all typed characters do now. A gradient costs about 40 characters
  however long its text is; coloring each letter by hand costs about 24 per letter.

A message that starts with one of these tags stays on the selected channel instead of going to OOC, even if the tag
isn't finished, as in `[color=red hi`. Any other leading `[` still means OOC.

## Approaches

**1. Let the tags through.** Stop escaping `[color]`, and leave it in the message all the way to the listener. This is
the smallest change and it is the old behavior with its faults: 33 accents and the language scrambler would
rewrite the tags, voices and speech triggers would read them, and per-letter tags would split words so that chat
filters and codewords no longer match.

**2. Swap each tag for an invisible character.** The marks travel through accents without being rewritten. A
mark inside a word still splits it, so accents and filters miss the words people color most carefully, and every
system that reads speech would have to know to skip the marks.

**3. Carry the style beside the words.** Chosen. The tags come off as the message enters chat, everything in between
handles plain words, and the style goes back on as the line is wrapped for the listener. It takes more code than the
others, because the style has to be matched up again after accents change the words, but that code is in one place and
nothing that reads chat has to change. The owner left this choice to the builder.

## How it works

### Style runs

`WGChatStyle` (Shared, pure, unit tested) parses typed text into plain words and a list of runs: start, length, colors,
motion. The client uses the same parser for the composer's preview.

Only a message a player sends is read for tags. What the game says again, through a recorder, a parrot or an echo, shows
any tag as text, so it can't carry styling past a staff block. It is applied at the entry of
`ChatSystem.TrySendInGameICMessage`, after the length and rate checks and before
prefixes, capitals and punctuation, and in `SubtleSystem.TryPrepare`. A radio or language prefix works whether
it is typed before the first tag or just inside it. A message with tags and no words is treated as empty.

The runs are held for the length of that one send, with their source, the way `_wgSpeechAction` holds a typed action.
Sends nest (a radio speaker repeats a line inside the line that caused it), so the held runs are a stack.

Three paths need more than that:

- **Radio** turns emphasis into tags before it scrambles the language, so the scrambler already works on marked-up
  text. Scrambling moves to the plain words, and both versions are marked up after it.
- **Radio speakers and telephones** say a line again through the same entry point. They are handed the plain words, and
  `WgRepeatStyle` holds the styling for that one send, since tags are only read from a player's own message.
- **Xeno hive chat** branches off after the entry. It is handed the message as typed, so it still shows tags as text.

### Paper

Written paper takes the gradient, rainbow and motion tags too. It reads its own tags (`[bold]`, `[head=1]`, `[color=red]`),
and those stay as typed. `WGPaperStyle.Markup` takes the new tags off the stored text and puts each run of words between
paper's own tags in a `wgstyle` tag, marked as paper so that the color isn't lightened for the chat's dark background. A
`[color]` inside a gradient wins there, as in chat. The stored text doesn't change, so the editor shows what was typed.
The letter limit, the reader's chat options and Reduced Motion all apply; `chatstyleblock` covers chat alone.

### Matching style to changed words

`WGChatStyle.Align` maps the runs from the words as typed to the words as heard:

1. Same text, or same length (muffled whispers): letter for letter.
2. Otherwise the two are matched word by word. A matched word keeps its letters' style, and a changed word
   stretches or squeezes its style over its new letters.
3. With too few words in common (a scrambled language, a whole replaced sentence), the style is spread over
   the new text in proportion, so a listener still sees the colors move as they were meant to.

It never fails: text it can't place takes the nearest style. It has a fixed cost limit, since it runs on player input
up to 5000 characters, and falls back to step 3 past it.

### On the wire

Styled words are sent as one tag with the words whole inside it: `[wgstyle="<runs>"]the words[/wgstyle]`. Filters,
codewords and drug-scrambled words match as before. The runs are written compactly, with neighbors of equal style
joined. A drug that tints a whole line wraps it from outside, where the player's style would hide the tint, so a line
tinted that way is drawn without its style.

A rich-text emphasis tag reads its size from the font around it, so `wgstyle` always sits innermost: each stretch of
bold, italic or small holds its own `wgstyle`. `WGChatEmphasis` writes both.

`[wgstyle]` typed by a player is escaped like any other unknown tag. Only the server writes it.

### Drawing

`WGStyleTag` (Client) pushes a font that wraps the current one, as `WGSpacedFont` does, and picks each letter's color
and offset by counting letters as they are drawn. Line wrapping and layout are untouched, because the wrapper reports
the inner font's metrics. A scrambled letter keeps the width of the real one.

A color put inside by something else, such as a filter hit or a codeword, wins over the style. The line's opacity is
kept, so chat fade still works.

Speech bubbles allow only listed tags, so `wgstyle` is added for say, whisper and emote bubbles. The saved chat log
writes colors as colored spans and leaves motion out.

### Who sees what

| Case | Result |
|---|---|
| Listener doesn't know the language | Scrambled words, style spread over them. |
| Muffled whisper | Style on the letters that got through. |
| Deaf listener | No style. |
| Radio | The words are styled. Channel, name and quotes keep the channel's color. |
| Radio speakers, intercoms, handhelds, telephones, camera monitors, other decks | The repeated line is styled too, never printed as code. |
| Quotes in an emote | Styled. An unstyled quote keeps the speech color. |
| Typed action before speech (`sighs*Hey`) | The words are styled; the action is not. |
| Admin log | The message as typed, tags included, so staff can see what was sent. |
| Replays | Styled. |

## Listener settings

In the Chat options tab, client-side and saved:

- **Styled chat:** Full (default), Colors only, Off. Colors only holds letters still and makes `[scramble]` plain;
  Off draws the words as if they were never styled. It changes lines already in the log too.
- **Brighten dark chat colors:** a slider from 0% (colors as picked) to 100% (a contrast of 7:1), at 35% by default,
  about 3:1. Lightens a color a player chose that is too close to the chat background. The color is turned up in its
  own hue first, so dark red becomes a stronger red, and is only mixed with white when that isn't enough. Channel and
  language colors are left as they are.
- **Show voice colors on radio:** off by default. The server marks voice colors in a radio line, and the listener's
  client draws them or leaves the channel's color.

The existing Reduced Motion setting holds all letters still and the rainbow fixed, whatever the setting above says.

## Abuse

- Emotes and subtles keep new lines, so a second line in a channel's exact color could pass for a chat line of its
  own. Later lines of a styled message are indented, which no real chat line is. The server also joins lines with a
  space in channels that don't keep them; today only the client does, and a modified client can skip it.
- At most 300 letters of a message move; the rest of it is drawn still. Colors have no limit beyond message length.
- `chatstyleblock <player> [true/false]` removes styling from what a player sends until it is lifted, across rounds.
  Their tags are dropped and their words go out plain. It needs the Admin flag and is logged, as
  `custommarkingblock` is.
- `wg.chat.style_enabled` and `wg.chat.style_motion` turn all styling or all motion off for the server, and
  `wg.chat.style_motion_letters` sets the 300.

## Composer

Beside Bold, Italic and Small, in one row of icon buttons with their names in the tooltips:

- **Color**, **Gradient** and **Effect** buttons that wrap the selection, or add a pair to type between, as the
  existing buttons do. Pressing one again on styled text takes it off.
- Color and Gradient open a small picker window with the saved palettes in it.
- **Palettes:** up to 16 named sets of one to eight colors, saved on the player's computer. A set can be copied
  and pasted as text, so players can trade them.
- The preview draws the message as others will see it, motion included, and uses the viewer's own settings.

The chat help popup lists the tags.

## Character voice color

Beside the chat font in the character creator: none (default), one color, or a gradient of up to eight, with a sample
line. It is saved with the profile, like the chat font, in one new database column.

- It colors speech and whispers where the player typed no color.
- A language's own color wins over it, because that color tells listeners which language they hear.
- It is left off radio, where the channel's color says which channel a line is on.
- It is left off whenever the voice heard is not the character's own: a voice mask, a voice override, a container that
  changes the voice, a name override, or a whisper from someone unseen. Those systems say so on
  `TransformSpeakerNameEvent`. Comparing names would not do, because ranks and staff markers also change the name.
- The brightness and Styled chat settings apply to it.

## Order of work

All of it ships in one pull request, at the owner's request. It was built in this order.

1. **Color and gradients everywhere.** Parser, alignment, wire tag, drawing, every channel, the `[` fix, both listener
   settings, the block command, help text and the composer preview. This alone answers the report.
2. **Composer tools.** Color and Gradient buttons, and palettes.
3. **Motion.** Rainbow, shake, wave, scramble, the letter limit and the Effect button.
4. **Voice color.** Character creator, profile and database.

## Checks

- Unit: parsing (nesting, unclosed, stray, escaped, bad colors), alignment (same, accented, scrambled, emptied, time
  limit at 5000 letters), wire format round trip, brightening.
- Integration: for each channel, a real client receives the style and no other typed tag. `ChatSpeechEscapeTest` keeps
  its font, icon and link cases, and its color cases change to expect color. A radio speaker repeats a styled line
  with no tag showing, and so does a telephone. A radio listener who doesn't know the language gets scrambled words and
  a line that parses. A filter and a codeword match a word colored letter by letter. A styled emote's second line is
  indented. A voice mask hides the voice color and a rank does not. A blocked player's words arrive plain.
- A real client started once per pull request, for the sandbox check, and looked at in the chat log and bubbles.

## Left to the builder

The run encoding, the alignment algorithm, picker layout, exact shake, wave and scramble timing, and where the block
is stored. NanoChat's `NanoChatEffectText` has shake, wave and rainbow math to share rather than copy.
