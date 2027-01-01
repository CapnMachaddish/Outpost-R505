# FieldOfDreams

A place off every chart where a player is held for a while and then sent home. The Lighthouse sends whoever breaks
one of its rules there (`WGCodaSiteSystem.Lighthouse.cs`); anything else can too, with `WGFieldOfDreamsSystem.Banish`.
Admins: `wgdream send <player> [seconds]` and `wgdream wake <player>`.

- **The place** is one grid on a map of its own, made the first time it is needed in a round (`EnsureField`). It is a
  honeycomb (`WGFieldOfDreamsSystem.Layout.cs`): every cell is a hexagon four tiles across and four up with its points
  at top and bottom, rows three tiles apart and every other row set two tiles across. The floor is the Field's own tile
  (`WGDreamFloor`), whose 24 variants draw one repeat of the honeycomb and are laid by position.
- **Blocks:** about three cells in ten are raised (`LayOut`), in clumps of two and three, and any ground they would cut
  off from the rest is raised too, so everywhere open can be walked to. A raised cell is one entity (`WGDreamHex*`)
  with one six-sided collider that takes in the front face drawn under it; it has nothing to damage. Each of its sides
  is drawn only where the cell beyond is open (`WGDreamHexVisuals`), so blocks that touch read as one platform, and it
  turns with the ground so it always sits square on its cell. There are five tops: plain, ringed, glass, brick and
  vented. Nothing grows on a block.
- **What grows:** open cells are stands of two or three trees of one kind, lone trees, meadows, thickets, marked ground
  (bricks, outlines, a ring of stones) or, most of them, bare with perhaps a tuft (`Plant`). Trees and marked ground
  go only where the two cells behind them are open, since a crown is drawn over whatever is behind it and a block's
  face lies over the top of the cell in front; undergrowth is kept far enough
  inside its cell to clear every side and the face of any block above; marked ground has nothing on it. There are six
  kinds of tree and a sapling, and seven kinds of undergrowth, each with several shapes; which shape one takes is set
  by its cell, so it is the same on both sides of the wrap. All of it is the game's own flora redrawn by
  `Tools/_WG/FieldOfDreams/art.py`, which also draws the blocks and the floor. The map is fully lit, so whoever is
  there can be seen, and a stand of trees adds light of its own (`WGDreamGlow*`); the Field's own art is drawn unlit,
  so it looks the same whatever light there is. Six watchers stand about, and are somewhere else when anyone comes
  within 2.5 tiles.
- **One way up:** the Field's blocks are drawn with a front, so it is always seen the same way up: the view of anyone
  standing on it is turned square to it and kept there (`Wrap`).
- **No edge:** the part that is walked is 48 by 42 tiles, 12 cells by 14, with a 20-tile margin of the same cells all
  round it. Whoever walks out of the middle is set down on the far side, where everything looks the same, so the Field
  goes on in every direction and there is nothing to find the end of. Whatever they are dragging comes round with
  them, and anything loose that ends up in the margin, thrown or dropped, is brought round within a second
  (`WrapLoose`), so nothing lies where it can be seen and not reached.
- **The way out:** a door already stands somewhere in the Field (`WGDreamExit`). Anyone who reaches it after 45
  seconds there (`MinStay`) is let out at once, and it moves somewhere else. The six watchers always face it, the short
  way round the wrap, so it can be found by going where they look; they are still elsewhere when anyone comes close.
- **Nothing of the Coda's leaves:** on the way out, by the door or by time, any exotic matter and anything else the
  Coda wants back (`WGCodaLure`) that the player carries is left lying in the Field.
- **Weather:** it is always raining there (`Rain`); the floor is a tile weather can fall on.
- **Its banner:** the biome that names the place (`WGBiomeFieldOfDreams`) holds Fluent keys, not words; the upstream
  banner shows a biome's name as written, so `WGFieldOfDreamsVisualsSystem` puts them into words after it.
- **Being held:** `Banish` unbuckles and unhooks the player, leaves a door where they stood, and sets them down on open
  floor in the Field for three minutes (`Stay`). While there the Field says something to them every half minute or
  so; it gives no Drift, and nothing about it warps what they see. Five seconds before their time is up a door opens beside them; then they
  wake at one of Caelestinus Central's arrival points. With no Central (a test map) they go back where they came from.
  The Coda's Echo is a copy of Central and is never where anyone wakes.
- **How it looks:** `WGFieldOfDreamsMapComponent` marks the map, and a client standing on it draws the world through
  `field.swsl` (`Content.Client/_WG/FieldOfDreams`). Nothing is moved or broken into blocks: brightness is mapped
  smoothly onto a deep teal, a lighter one and white, pink and blue are left as they are, anything not the Field's own
  gets a faint pale line round it, bright things glow a little into what is round them, a slow mist lies over the
  ground (its waves fit the 48 by 42 repeat, so it is the same on both sides of the wrap), and the edges of the view
  soften away. It takes hold over 2.5 s; with reduced motion the mist stands still. The client also sheds flakes from
  each tree in its own colour and hangs pale motes in the air.
- **How it sounds:** the grid's own music (`WGFieldOfDreamsMusic`) is the Choir's, a long way down. Three of its pieces
  (nocturne, lament, kyrie) are remade by `Tools/_WG/FieldOfDreams/warp_music.py` from their low voices only, the
  turned ones among them, with the soprano an octave under itself (backwards, in the kyrie): slowed by a fifth to a
  quarter, dropped three to four semitones, set swaying, and put in a room that is louder than the singing in it. A
  different one is picked each time round.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/FieldOfDreams/WGFieldOfDreamsCommand.cs`](WGFieldOfDreamsCommand.cs)
- [`Content.Server/_WG/FieldOfDreams/WGFieldOfDreamsComponents.cs`](WGFieldOfDreamsComponents.cs)
- [`Content.Server/_WG/FieldOfDreams/WGFieldOfDreamsSystem.cs`](WGFieldOfDreamsSystem.cs)
- [`Content.Server/_WG/FieldOfDreams/WGFieldOfDreamsSystem.Layout.cs`](WGFieldOfDreamsSystem.Layout.cs)

### Shared

- [`Content.Shared/_WG/FieldOfDreams/WGDreamHexVisuals.cs`](../../../Content.Shared/_WG/FieldOfDreams/WGDreamHexVisuals.cs)
- [`Content.Shared/_WG/FieldOfDreams/WGDreamTreeComponent.cs`](../../../Content.Shared/_WG/FieldOfDreams/WGDreamTreeComponent.cs)
- [`Content.Shared/_WG/FieldOfDreams/WGFieldOfDreamsMapComponent.cs`](../../../Content.Shared/_WG/FieldOfDreams/WGFieldOfDreamsMapComponent.cs)

### Client

- [`Content.Client/_WG/FieldOfDreams/WGFieldOfDreamsVisualsSystem.cs`](../../../Content.Client/_WG/FieldOfDreams/WGFieldOfDreamsVisualsSystem.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/FieldOfDreams/FieldOfDreamsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/FieldOfDreams/FieldOfDreamsTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/FieldOfDreams/field.yml`](../../../Resources/Prototypes/_WG/FieldOfDreams/field.yml)

### Localization

- [`Resources/Locale/en-US/_WG/FieldOfDreams/field-of-dreams.ftl`](../../../Resources/Locale/en-US/_WG/FieldOfDreams/field-of-dreams.ftl)

### Textures

- [`Resources/Textures/_WG/FieldOfDreams/ground.rsi/`](../../../Resources/Textures/_WG/FieldOfDreams/ground.rsi/)
- [`Resources/Textures/_WG/FieldOfDreams/hex.rsi/`](../../../Resources/Textures/_WG/FieldOfDreams/hex.rsi/)
- [`Resources/Textures/_WG/FieldOfDreams/plants.rsi/`](../../../Resources/Textures/_WG/FieldOfDreams/plants.rsi/)
- [`Resources/Textures/_WG/FieldOfDreams/Shaders/field.swsl`](../../../Resources/Textures/_WG/FieldOfDreams/Shaders/field.swsl)
- [`Resources/Textures/_WG/FieldOfDreams/Tiles/attributions.yml`](../../../Resources/Textures/_WG/FieldOfDreams/Tiles/attributions.yml)
- [`Resources/Textures/_WG/FieldOfDreams/Tiles/floor.png`](../../../Resources/Textures/_WG/FieldOfDreams/Tiles/floor.png)
- [`Resources/Textures/_WG/FieldOfDreams/trees.rsi/`](../../../Resources/Textures/_WG/FieldOfDreams/trees.rsi/)

### Audio

- [`Resources/Audio/_WG/FieldOfDreams/attributions.yml`](../../../Resources/Audio/_WG/FieldOfDreams/attributions.yml)
- [`Resources/Audio/_WG/FieldOfDreams/kyrie.ogg`](../../../Resources/Audio/_WG/FieldOfDreams/kyrie.ogg)
- [`Resources/Audio/_WG/FieldOfDreams/lament.ogg`](../../../Resources/Audio/_WG/FieldOfDreams/lament.ogg)
- [`Resources/Audio/_WG/FieldOfDreams/nocturne.ogg`](../../../Resources/Audio/_WG/FieldOfDreams/nocturne.ogg)

### Tools

- [`Tools/_WG/FieldOfDreams/art.py`](../../../Tools/_WG/FieldOfDreams/art.py)
- [`Tools/_WG/FieldOfDreams/warp_music.py`](../../../Tools/_WG/FieldOfDreams/warp_music.py)

## Non-modular edits

None.

<!-- WOLFGATE-GENERATED END -->
