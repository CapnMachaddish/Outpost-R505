# RaceProtogen

What only a Protogen can do, and the visor, which IPCs, Synths and synthetic bodies of any other species have too. Every piece is a component on the abstract prototype
`WGProtogenBody` (`body.yml`), which `MobProtogen` inherits. `WGProtogenReadySystem` holds the refusals they share.

- **Visor** (`WGProtogenVisorSystem`): the action opens a wheel of moods (`visor.yml`), one change every 3 seconds. A laugh, a cry, a
  scream or a growl shows for 5 seconds by itself, unless the visor is held blank. The server decides what is shown twice a second
  and sends no mood while a mask, a helmet or a cloak covers the visor. A character without a visor of their own has the mood's
  color on the sprite layer of the visor marking, so the marking and the saved character keep their own colors. The two visors that
  can be colored are listed in `body.yml` with the light their dark art needs. Any other head only gets the examine line. Another
  system adds an effect by handling `WGVisorLookEvent`, and asks `IsVisible` before it says anything about the visor.
- **Visor editor** (`WGVisorEditor`): a tab of the character creator, for a character whose body has `WGProtogenVisorComponent`, by its
  species or by its biotype (`WGVisorCode.VisorOf`). See below.
- **IPCs and Synths** have the same component, set up in `body.yml` here and in `RaceIpc`. It is `optional` there: until the player
  makes one, no mood is held or shown, there is no action and the marking is left alone. See "On an IPC and a Synth" below.
- **Night watch** (`WGNightWatchSystem`): an action, changed only while awake, leaves the sensors on for the next sleep. While
  its owner sleeps by choice, lying down and unbound, running feet within 3 tiles or its name said aloud within 10 give one ping, then
  nothing for 30 seconds. The owner gets a popup, a chat line and a sound that name nobody and point nowhere; no component or
  entity is sent. Walking, sneaking, whispering, cloaked and phased bodies are never noticed. `BedSystem` leaves out the sleep
  bonus for `WGKeepingWatchComponent`. It doesn't use the `Vigil` module: a vigil needs its keeper standing, awake and
  still, and ends when they lie down.
- **Paired friend** (`WGPairedFriendSystem`): a right-click question, answered through `PlayerAsk`. Once a second the Protogen feels
  whether the friend is well, hurt (25 damage) or down, within 40 tiles on the same ship or ground, as one heart in the colour
  of the state. While the friend is down, and only then, `DownedFriend` gets their body and shows the arrow. When they go
  down the Protogen is slowed for 3 seconds and its visor glitches. An EMP on either breaks the link for 2 minutes, and a cloaked
  friend can't be felt. The pairing belongs to the two players: it ends when either leaves the body, and the wait of 15 minutes
  is kept by player. The heartbeat on the visor is a line on examine until there is art for it.
- **Ramsticks** (`WGRamstickSystem`, `ramsticks.yml`): three snacks from the autolathe that only a Protogen's stomach takes. For 3
  minutes one makes the visor shimmer, one adds a chime to speech and one makes the visor flicker. The third within 10 minutes
  brings a minute of hiccups. Anyone else who bites one takes 2 damage to the head and keeps the stick. They borrow the art of a data
  stick, in a wrapper, but carry no program. One costs a sheet each of steel, glass and plastic on any lathe.

## The visor a player makes

`WGVisorDesign` holds the shape, the screen and a face for each mood the player changed. A face has eyes, a mouth and two extras,
each one a glyph or a pair of them. `WGVisorCode` writes all of it as one line and reads it back. Reading clamps every number and
drops every name it doesn't know, and the server writes the line anew before it saves or sends it, so nothing else gets through. There is no
free text and no drawing by hand.

- **Saved** in the profile's stored markings, as an entry without an `@`, which builds without this module skip. The density of
  `CharacterSize` is stored the same way, so neither needed a migration. An empty line means the visor marking. `EnsureValid`
  empties it for a body without a visor, as that of a Vulpkanin who becomes organic.
- **On a severed head** it is `WGSeveredVisorComponent`, dark. A head put on another body doesn't take the visor along.
- **On the body** it is `HumanoidAppearanceComponent.Visor`, which clones and copies take along.
- **Added later**: the material, the speed and the strength come last in the group of the screen, and the animation of one mood last in
  that mood. They are only written when they say something new, so a line from before stays as it is, and a build from before skips
  them.
- **Drawn** by `WGVisorRaster` on a grid of half pixels over the head, cut to the head's own pixels (`wgVisorHead`). `WGVisorSprites`
  makes a lit and a glowing sprite from it once for each mood, one for each time the screen is drawn, and keeps the last 256 or 48 MB. A
  body that waits for its sprite goes on showing the last one. The two layers go right above the snout layer, and the visor marking
  and the eyes are hidden under them.
- **Cost**: a sheet of a head is 16 KB for each frame, and there are one or two of them, as a screen that glows as a whole has no lit
  one. A still face has 1 frame, one that blinks 2, and one with an idle animation 9, so 16 to 295 KB for a mood. Speed only changes
  how long a frame shows, and strength and material what is in it, so none of them adds a frame. The cache holds about 170 faces that
  all move and have both sheets, or 256 that glow as a whole. A face is drawn once, and then costs its layers on screen: two, or one
  that glows as a whole.
- **Idle animation**: `WGVisorMotion` is what moves, in one of three speeds and three strengths. A mood without one of its own moves as
  at rest. The face stops where a mouth or an eye would mostly leave the screen. Blinking and the animation are frames of the sprite.
  With reduced motion on there is one frame.
- **Materials** (`WGVisorMaterial`): glass, nanites, old tube, lamp matrix and hologram. Shine sets how much of one shows. Nanites shift
  with the steps of the animation.
- **Small glyphs**: a pixel of the face looks at its middle only, so a line shrunk below a pixel could fall between two of them. `Kept`
  finds what would be lost that way and puts it back.
- **Faces**: a mood (`wgVisorMood`) with a `label` has one. It is the player's, or that of the mood it is `like`, or the one in
  `visor.yml`. `WGVisorRest` is the face while no mood is held and is never sent.
- **Shapes**: `Tools/_WG/RaceProtogen/gen_visor.py` writes the outlines, the glyphs and the heads to `visor_shapes.yml`: which pixels
  are head, and where a visor of 100% is on it. Run it again when one of the head sprites in its `HEADS` changes. A shape that players
  can have saved keeps its ID.

### On an IPC and a Synth

- **A Synth** ticks **Make My Own Visor**. It lies above the head and snout markings, takes the place of the two visor markings, and is
  hidden with the snout like a Protogen's. It starts as smooth dark glass without a rim.
- **An IPC** has a screen (`WGVisorKind.Screen`, which the strings get as `$kind`). `heads` names the seven chassis heads that are a
  monitor, by marking. Any other head has nothing to show it on, and the editor says so. The glass of every monitor is five pixels wide
  and high, so the parts of a face are closer together there (`spread`). It starts as an amber tube with lines. A mask leaves it in
  sight, and so does an open helmet. A helmet that closes over the face hides it.
- **Covered** goes by the snout layer (`WGVisorHeads.IsCovered`), as what closes over a face hides that. Neither machine species hides its
  snout, so `HideLayerClothingSystem` does it only for one whose player made a visor.
- **The head in the editor** is the one the character spawns with. The profile of an IPC whose player never picked a chassis has none, so
  `WGVisorHeads.Find` adds the default first, as the body does.
- **Change Screen** has the moods on its wheel, so an IPC has no second action. It leaves them out where there is no screen to show them. `WGLiveScreenSystem` in `RaceIpc` keeps the pictures. A mood
  and a picture take each other's place and share the wait. A reboot, low charge and a shutdown come in through
  `WGVisorLookEvent.Status` as moods of their own (`status`, no name and no label), over everything else.
- **Where a wheel opens** (`OpenBeside`): at the mouse, or beside the body when it would lie over that, so the face stays in sight.
- **Protogens only**: the night watch, the ramsticks and the paired friend are on `WGProtogenBody`, so their effects are too.

### On a synthetic body of another species

A synthetic Vulpkanin has a visor as a Synth does: only once its player ticks **Make My Own Visor**, with the same start and the mood wheel.

- **Where it comes from**: `synthetic_visors.yml` has a `wgBiotypeExtra` for each head (see the Biotype README). The server adds the component to a
  body, and the client to a doll. The client gets `Optional`, `Head` and `Above` from the server, as they aren't on the mob's prototype. Any other field that
  an entry sets and a client reads has to be networked too.
- **Heads**: `natural` in `gen_visor.py` places a band over the eyes and mouth on the bare head sprite and drops loose hairs and twigs. Snouts
  are left out, as they differ, so a long one sticks out from under the visor in profile. Every species that can be picked has a head. Dwarves,
  Felinids and Oni share the Human one.
- **Layers**: above the head, snout and eye markings, below hair, ears and horns. It is hidden with the snout. There is no marking that it takes the
  place of. The pictures of the live screen stay an IPC's.
- **A new species** needs a line in `HEADS`, a run of the script and an entry. `SyntheticVisorTest` fails without them.
- **Cost**: the sheets are those of any other head, so the numbers above hold. A synthetic body without a visor costs one look each half second.

### On a custom body

A decoration part of a `BodyRig` body can be its visor (`BodyRigPart.Visor`, one for a body, set with **Visor** in the character
studio). What the player draws for it on each side is the outline of the screen. `WGVisorParts` has the rules.

- **Making one**: a character that starts a custom body gets its present visor as such a part, from its visor marking or from its own
  design (`BodyRigSystem.Visor.cs`). **Add a species marking** makes one of a visor marking too. In a body that has one already, the
  second is a drawing.
- **Drawn**: the part is baked with the body, and the face goes over it on layers of its own at the part's depth. `WGVisorCut` finds
  what shows of the part in a frame, and `WGVisorScreen.Drawn` lays the face on that. A face is as large as on the head, or a whole
  number of times that on a larger screen. From the side it runs back from the front edge. A screen at the back shows no face. An
  outline over 32 pixels is drawn in whole pixels. Frames that only move the part share its sprite.
- **Without a design** a mood colors the art of the part, as it colors a visor marking. On an IPC only a fault does. With one the face also covers parts in the
  color of the eyes.
- **Covered**: headgear covers a visor that is on the head, unless the body hides that headgear. On another part, the server counts it
  as covered by a garment that is drawn over it. A lost part takes the face along, and a body that is removed or blocked leaves the
  plain visor.
- **Other species** with an organic body show the art as drawn. Only a body with `WGProtogenVisorComponent` draws a face.
- **Stored** in version 12 of `BodyRigCodec`, which only bodies with a visor are written in, so no other hash changes. The upload is
  validated, limited and blocked like any body. The design and the faces stay with the character.
- **Editing**: the Visor tab shows the visor on the body, with a button for the studio in place of the outline. In the studio,
  **Edit Faces and Screen** opens the same editor in a window (`WGVisorWindow`) on the body that is open, and the dolls follow it.

A Protogen with the synthetic biotype has the body of an IPC, so it has no night watch.

Tests: `VisorTest`, `VisorDrawTest`, `VisorDesignTest`, `VisorBodyTest`, `MachineVisorTest`, `SyntheticVisorTest`, `NightWatchTest`, `PairedFriendTest`, `RamstickTest`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/RaceProtogen/Pair/WGPairedFriendComponents.cs`](Pair/WGPairedFriendComponents.cs)
- [`Content.Server/_WG/RaceProtogen/Pair/WGPairedFriendSystem.cs`](Pair/WGPairedFriendSystem.cs)
- [`Content.Server/_WG/RaceProtogen/Ramstick/WGRamstickComponents.cs`](Ramstick/WGRamstickComponents.cs)
- [`Content.Server/_WG/RaceProtogen/Ramstick/WGRamstickSystem.cs`](Ramstick/WGRamstickSystem.cs)
- [`Content.Server/_WG/RaceProtogen/Visor/WGProtogenVisorSystem.cs`](Visor/WGProtogenVisorSystem.cs)
- [`Content.Server/_WG/RaceProtogen/Watch/WGNightWatchComponents.cs`](Watch/WGNightWatchComponents.cs)
- [`Content.Server/_WG/RaceProtogen/Watch/WGNightWatchSystem.cs`](Watch/WGNightWatchSystem.cs)
- [`Content.Server/_WG/RaceProtogen/WGProtogenReadySystem.cs`](WGProtogenReadySystem.cs)

### Shared

- [`Content.Shared/_WG/RaceProtogen/Visor/HideLayerClothingSystem.Visor.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/HideLayerClothingSystem.Visor.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/HumanoidAppearanceComponent.Visor.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/HumanoidAppearanceComponent.Visor.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/HumanoidCharacterProfile.Visor.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/HumanoidCharacterProfile.Visor.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGProtogenVisorComponent.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGProtogenVisorComponent.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGSeveredVisorComponent.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGSeveredVisorComponent.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorCode.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorCode.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorDesign.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorDesign.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorHeads.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorHeads.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorMoodPrototype.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorMoodPrototype.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorParts.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorParts.cs)
- [`Content.Shared/_WG/RaceProtogen/Visor/WGVisorShapePrototypes.cs`](../../../Content.Shared/_WG/RaceProtogen/Visor/WGVisorShapePrototypes.cs)
- [`Content.Shared/_WG/RaceProtogen/Watch/WGNightWatchActionEvent.cs`](../../../Content.Shared/_WG/RaceProtogen/Watch/WGNightWatchActionEvent.cs)

### Client

- [`Content.Client/_WG/RaceProtogen/BodyRigSystem.Visor.cs`](../../../Content.Client/_WG/RaceProtogen/BodyRigSystem.Visor.cs)
- [`Content.Client/_WG/RaceProtogen/HumanoidProfileEditor.Visor.cs`](../../../Content.Client/_WG/RaceProtogen/HumanoidProfileEditor.Visor.cs)
- [`Content.Client/_WG/RaceProtogen/UI/CharacterStudioWindow.Visor.cs`](../../../Content.Client/_WG/RaceProtogen/UI/CharacterStudioWindow.Visor.cs)
- [`Content.Client/_WG/RaceProtogen/UI/WGVisorEditor.cs`](../../../Content.Client/_WG/RaceProtogen/UI/WGVisorEditor.cs)
- [`Content.Client/_WG/RaceProtogen/UI/WGVisorView.cs`](../../../Content.Client/_WG/RaceProtogen/UI/WGVisorView.cs)
- [`Content.Client/_WG/RaceProtogen/UI/WGVisorWindow.cs`](../../../Content.Client/_WG/RaceProtogen/UI/WGVisorWindow.cs)
- [`Content.Client/_WG/RaceProtogen/WGProtogenVisorSystem.cs`](../../../Content.Client/_WG/RaceProtogen/WGProtogenVisorSystem.cs)
- [`Content.Client/_WG/RaceProtogen/WGProtogenVisorSystem.Severed.cs`](../../../Content.Client/_WG/RaceProtogen/WGProtogenVisorSystem.Severed.cs)
- [`Content.Client/_WG/RaceProtogen/WGProtogenVisorSystem.Wheel.cs`](../../../Content.Client/_WG/RaceProtogen/WGProtogenVisorSystem.Wheel.cs)
- [`Content.Client/_WG/RaceProtogen/WGVisorMoodWheel.cs`](../../../Content.Client/_WG/RaceProtogen/WGVisorMoodWheel.cs)
- [`Content.Client/_WG/RaceProtogen/WGVisorRaster.cs`](../../../Content.Client/_WG/RaceProtogen/WGVisorRaster.cs)
- [`Content.Client/_WG/RaceProtogen/WGVisorScreen.cs`](../../../Content.Client/_WG/RaceProtogen/WGVisorScreen.cs)
- [`Content.Client/_WG/RaceProtogen/WGVisorSprites.cs`](../../../Content.Client/_WG/RaceProtogen/WGVisorSprites.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/MachineVisorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/MachineVisorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/NightWatchTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/NightWatchTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/PairedFriendTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/PairedFriendTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/RamstickTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/RamstickTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/SyntheticVisorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/SyntheticVisorTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorBodyTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorBodyTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorDesignTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorDesignTest.cs)
- [`Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorTest.cs`](../../../Content.IntegrationTests/Tests/_WG/RaceProtogen/VisorTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/RaceProtogen/body.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/body.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/pair.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/pair.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/ramsticks.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/ramsticks.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/synthetic_visors.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/synthetic_visors.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/visor.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/visor.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/visor_shapes.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/visor_shapes.yml)
- [`Resources/Prototypes/_WG/RaceProtogen/watch.yml`](../../../Resources/Prototypes/_WG/RaceProtogen/watch.yml)

### Localization

- [`Resources/Locale/en-US/_WG/RaceProtogen/general.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/general.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/pair.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/pair.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/ramstick.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/ramstick.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/visor-editor.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/visor-editor.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/visor.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/visor.ftl)
- [`Resources/Locale/en-US/_WG/RaceProtogen/watch.ftl`](../../../Resources/Locale/en-US/_WG/RaceProtogen/watch.ftl)

### Tools

- [`Tools/_WG/RaceProtogen/gen_visor.py`](../../../Tools/_WG/RaceProtogen/gen_visor.py)

## Non-modular edits

- [`Content.Client/Humanoid/HumanoidAppearanceSystem.cs`](../../../Content.Client/Humanoid/HumanoidAppearanceSystem.cs)
  - the doll wears the visor the player made
  - a visor goes and comes back with the layer it is on, before the server confirms it
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs)
  - the Visor tab comes and goes with the species
  - the mood being edited stays on the new doll
  - a visor that was switched off is that character's too
  - another head of an IPC can have a screen or none
- [`Content.Server/Bed/BedSystem.cs`](../../Bed/BedSystem.cs): a Protogen that leaves its sensors awake gives up the sleep bonus
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs): a visor the player made goes there too
- [`Content.Shared/Clothing/EntitySystems/HideLayerClothingSystem.cs`](../../../Content.Shared/Clothing/EntitySystems/HideLayerClothingSystem.cs): a visor its player made is covered with the snout
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../../Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs)
  - copies wear the same visor
  - the visor the player made
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs): a visor stays within its limits, and only a body with one keeps it
- [`Resources/Prototypes/_HL/Entities/Mobs/Player/synth.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Player/synth.yml): a visor its player can make
- [`Resources/Prototypes/_HL/Entities/Mobs/Species/synth.yml`](../../../Resources/Prototypes/_HL/Entities/Mobs/Species/synth.yml): the visor its player made shows in the creator
- [`Resources/Prototypes/_Mono/Body/Organs/protogen.yml`](../../../Resources/Prototypes/_Mono/Body/Organs/protogen.yml): takes ramsticks as well as everything else
- [`Resources/Prototypes/_Mono/Entities/Mobs/Player/protogen.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Player/protogen.yml): the visor and the rest of what only a Protogen can do; WGMachineBody is shared with IPCs and Synths
- [`Resources/Prototypes/_Mono/Entities/Mobs/Species/protogen.yml`](../../../Resources/Prototypes/_Mono/Entities/Mobs/Species/protogen.yml): the creator's doll shows its visor
- [`Resources/Prototypes/Entities/Structures/Machines/lathe.yml`](../../../Resources/Prototypes/Entities/Structures/Machines/lathe.yml): ramstick snacks

<!-- WOLFGATE-GENERATED END -->
