# Harness

Drives a real Wolfgate client with text commands, so an agent can try a change in the game from a shell and bring back
pictures. `Tools/_WG/Harness/harness.py` starts a local server and clients; a dev-only assembly in the client,
`Content.Client.Harness`, reads the commands, clicks and types through the engine's own input path, and answers in
text. Nobody's mouse, keyboard or focus is used: on Windows the client's window sits beyond the last monitor.

## Start

```powershell
python Tools/_WG/Harness/harness.py up one             # build if there is no build, start a server, join the game
python Tools/_WG/Harness/harness.py up one --lobby     # the same, but stop in the lobby
python Tools/_WG/Harness/harness.py send one "state"   # one command, one answer
python Tools/_WG/Harness/harness.py script one a.txt   # a file of commands; "-" for standard input
python Tools/_WG/Harness/harness.py down               # stop everything it started
```

`one` is the client's id and user name. Every later command names it. In a file of commands `#` starts a comment, a
failed command stops the script, and `-` in front of a command lets it fail.

- **Build.** `up` builds only when there is no build. After changing code run `harness.py build` (server, client and
  harness, DebugOpt) with everything stopped, or `up one --build`.
- **More clients.** `harness.py client start two` joins the same server. Each client takes about 4 GB of memory and
  1 GB of video memory.
- **Server settings.** `--cvar name=value`, `--map <station prototype>`, `--fresh` for an empty database. Without
  `--lobby` the round starts at once on the development map. Planet networks are off because they take minutes to
  form; `--cvar wg.planet_networks=true` turns them on.
- **Client settings.** `--size 1600x900`, `--user Name`, `--show` to leave the window on the screen, `--sound`. The
  settings, characters and keys are the worktree's own, in `bin/Content.Client/user_data`, not the computer owner's.
- **Logs** are `bin/harness/server.log` and `bin/harness/client-<id>.log`.
- **Rights.** Every client is a host admin, so `cmd` reaches every server command; `cmd deadmin` makes it a plain player.
- **Characters** are random at first and kept in `bin/harness/server/data/preferences.db` (SQLite) until `--fresh`. Make
  one in the lobby's Character page. With the client stopped, money can be set there:
  `update profile set bank_balance = 2000000`.

Quote a whole command for the shell. PowerShell turns a bare `1,2` into two words and eats inner double quotes in some
versions; a script file has no such trouble.

## Commands

| Command | Does | Example |
|---|---|---|
| `ui [selector] [--hidden] [--all]` | Lists what is on the screen, or in a match. `--hidden` adds what is scrolled away or behind a window, `--all` the controls that only hold others | `ui :BaseWindow` |
| `click <selector> [--at x,y] [--hold s]` | Left click, in the middle or at a point counted from the control's top left corner. `rclick` clicks right, `hover` only points and waits for the tooltip | `click #NavRadar --at 280,203 --hold 1.5` |
| `drag <selector> <x,y>` | Drags a control to a point in window pixels | `drag :OptionsMenu>#TitleLabel 300,40` |
| `scroll <selector> <notches>` | Turns the mouse wheel over a control; down is positive | `scroll #Contents -5` |
| `type <selector> <text>` | Clicks a text box and replaces its text; `--append` adds to it | `type :ChatInputBox Hello there` |
| `submit` | Presses Enter | `submit` |
| `shot <name> [ui [selector]\|world]` | A PNG of the window, of one control, or of the game view without the UI | `shot menu ui :OptionsMenu` |
| `record <name> <seconds> [fps] [ui\|world]` | Saves frames while the next commands run; `record stop` ends it early | `record burst 4 20 world` |
| `cmd <command> [--wait s]` | Runs a console command and gives what the console printed | `cmd tp 10 5` |
| `state [seconds]` | Screen, own character and position, open windows, and the popups and chat of the last 15 seconds | `state 5` |
| `key <function> [tap\|down\|up] [seconds]` | Presses the keys bound to a function; `key list` names them | `key MoveRight tap 0.5` |
| `action [prototype] [target]` | Uses one of the character's actions, or lists them. A targeted action needs an entity or a point | `action ActionScream` |
| `world list [word] [--radius n] [--inside]` | Entities near the character, nearest first. `--inside` adds what is in pockets, bodies and machines | `world list locker` |
| `world click <target> [how]` | Clicks in the game: `use` (left click), `alt`, `activate`, `examine` or `rclick` | `world click Autolathe activate` |
| `world point <target>`, `world drag <from> <to>` | Moves the pointer there, or drags from one to the other | `world drag me +2,0` |
| `wait <seconds>` | Waits | `wait 1.5` |
| `waitfor <what> [--timeout s]` | Waits for `ui <selector>`, `gone <selector>`, `screen lobby\|game`, `popup <text>`, `chat <text>`, `entity <word>` or `recorded` | `waitfor popup "too tired"` |
| `quit` | Closes the client | `quit` |

A target in the world is an entity's number from `world list`, a prototype, a part of a name, `me`, a map position
`386,-255`, or a step from the character `+1.5,0`. `world click` answers with what the click landed on, which may be
something on top of what you asked for.

Keys go to a text box while one has the focus, as they do for a person: `key TextReleaseFocus` lets go of it. A move
shows in `state` about half a second later.

`harness.py clip one burst out.mp4` joins a recording's frames with ffmpeg. Give `--fps` when it wasn't 20.

## Reading `ui`

```text
window 1280x720, 28 controls, 9 more scrolled away or covered (--hidden)
@240 OptionsMenu "Game Options" [277,149,724,407]
 @252 LineEdit #WgSearchBar "(Search settings, keybinds or keys...)" [286,180,706,28]
 @260.t0 Tab "General" [286,251,67,22] (selected)
 @260.t3 Tab "Audio" [498,251,53,21]
 @275 CheckBox #DiscordRich "Enable Discord Rich Presence" [295,376,677,21] (pressed)
 @290 Button #ApplyButton "Save & Apply" [877,502,108,26] (disabled)
```

Each line is a control: its number, type, `#name`, text, `[x,y,width,height]` in window pixels, and anything special
about it. The number stays the same for as long as the control lives. A button carries the text of the labels in it, a
picture button its tooltip, an item slot the item in it, an empty text box its hint in brackets. Indented lines are
inside the line above them. Controls scrolled away or covered are only counted, but a selector still finds them, and
`click` and `type` scroll them into view. Ask for one window (`ui :OptionsMenu`) rather than the whole screen. Inventory
and hand slots are `:SlotControl`, empty ones too when asked for by that.

A selector picks controls out of that list:

- `#ApplyButton` by name, `:Button` by type or base type, `@290` by number, `=Audio` by whole text, `~Audi` by a part of
  it. Letter case doesn't matter in text.
- Plain words are a whole text if some control has it, and a part of one otherwise.
- They join: `:Tab=Audio`, `:Button~Save`. `>` looks inside a match: `:OptionsMenu>#CloseButton`.
- `[1]` picks the second of several. Without it, a command that needs one control fails and lists the matches.
- Put quotes around text with `>` or `[` in it, and around a selector with spaces before the text of `type`:
  `type ":MentorHelpWindow > :TextEdit" How do I refuel?`

`click` fails with a reason when a control is disabled, hidden, outside the window or covered by another.

## Scenes

A window, by hand:

```text
click #OptionsButton
waitfor ui :OptionsMenu
click :Tab=Audio
shot audio ui :OptionsMenu
click :OptionsMenu>#CloseButton
waitfor gone :OptionsMenu
```

From the lobby into the round, then a line of chat (`up one --lobby`):

```text
cmd startround --wait 5
waitfor ui "Join Round" --timeout 120
click "Join Round"
click "Station Roles"
click :JobListItem=Vagrant
waitfor screen game --timeout 60
type :ChatInputBox Hello there
submit
waitfor chat "hello there"
shot hello
```

Something in the world, a popup and a clip. The numbers of `spawn` are a map position, here a step from the one `state`
gives:

```text
state
cmd spawn ClothingOuterHardsuitEngineering 386.2 -256.9
waitfor entity ClothingOuterHardsuitEngineering
world click ClothingOuterHardsuitEngineering
key OpenInventoryMenu
click #SlotButton_outerClothing
waitfor ui #SlotButton_outerClothing~hardsuit
record scream 3 20 ui
action ActionScream
state 3
shot suited
waitfor recorded
```

A refusal that shows as a popup reads the same way: do the thing, then `waitfor popup "can't fly"` and `shot refused`.
For two sides of one event, start a second client: one fires from the gunnery console while the other records the hull.

A popup is gone in a second or two. `state` and `waitfor popup` still know it afterwards, but take a `shot` at once to
have it in the picture. On a busy computer the client may draw 2 frames a second for a while (`state` says): wait for a
condition with `waitfor` and not for a number of seconds.

## What it can't do

- Judge sound, or how the game feels to the hand. It can say a sound was not tested, not that it fits.
- Show the sandbox at work. The harness needs the engine's internals, so its client runs with the sandbox off:
  `harness.py sandbox` loads the client without the harness and with the sandbox on.
- Give timings worth quoting. The client runs at a low priority, beside whatever else the computer does; `state` says
  how many frames a second it draws.
- Click what is off the screen. In the world, move the character first (`cmd tp`, `key MoveUp`).
- Use a headless client, or click in a window popped out of the main one. `ui` lists those windows too.
- Stay off the screen on Linux and macOS. Run it under `xvfb-run` there.

## How it stays away from players

- Packaging copies three named assemblies (`Content.Packaging/ClientPackaging.cs`); this isn't one of them.
- It is built into `bin/Content.Client.Harness`, a folder a client only reads when started with `--mount-dir`.
- It carries `SkipIfSandboxed`. A released client can't turn the sandbox off, so it would leave the assembly out.
- Without `--cvar wg.harness.name=<id>` it does nothing.

## How it works

The driver writes `<number>.cmd` files to `harness/<id>/inbox` in the client's user data folder. `HarnessHost` takes
them in order, one at a time, and writes `outbox/<number>.json`: one line with `seq`, `ok`, and `data` or `error`.
`--json` prints that line as it is. Each command runs over several frames, as a person's would.

`HarnessInput` puts mouse and key events in the engine's window event queue, where the operating system's own go, and
holds the pointer and the focus on the harness's values. It reaches for private members of `Clyde` by name; when an
engine update renames one, the client's log and the driver say which. `Protocol` has the selectors and the answer
format, with no engine in it, and is what `HarnessProtocolTest` tests.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Unit tests

- [`Content.Tests/_WG/Harness/HarnessProtocolTest.cs`](../../../Content.Tests/_WG/Harness/HarnessProtocolTest.cs)

### Tools

- [`Tools/_WG/Harness/Content.Client.Harness/Content.Client.Harness.csproj`](../../../Tools/_WG/Harness/Content.Client.Harness/Content.Client.Harness.csproj)
- [`Tools/_WG/Harness/Content.Client.Harness/EntryPoint.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/EntryPoint.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/HarnessCommands.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/HarnessCommands.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/HarnessCommands.Shots.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/HarnessCommands.Shots.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/HarnessCommands.State.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/HarnessCommands.State.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/HarnessCommands.World.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/HarnessCommands.World.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/HarnessCVars.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/HarnessCVars.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/HarnessHost.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/HarnessHost.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/HarnessInput.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/HarnessInput.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/HarnessUi.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/HarnessUi.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/Protocol/CommandLine.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/Protocol/CommandLine.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/Protocol/HarnessResult.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/Protocol/HarnessResult.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/Protocol/UiNode.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/Protocol/UiNode.cs)
- [`Tools/_WG/Harness/Content.Client.Harness/Protocol/UiSelector.cs`](../../../Tools/_WG/Harness/Content.Client.Harness/Protocol/UiSelector.cs)
- [`Tools/_WG/Harness/harness.py`](../../../Tools/_WG/Harness/harness.py)

## Non-modular edits

- [`Content.Tests/Content.Tests.csproj`](../../../Content.Tests/Content.Tests.csproj): the harness's own logic, without its assembly, which only a dev client may load
- [`SpaceStation14.slnx`](../../../SpaceStation14.slnx): built with the rest so it keeps up with the game; a client loads it only when told to

<!-- WOLFGATE-GENERATED END -->
