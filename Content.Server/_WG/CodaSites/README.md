# CodaSites

Seven small places, and an echo of Central that goes by another name each round (Afterimage, The Hollow Hour...), far out in the Lattice's Coda (95 to 130 km). `WGCodaSiteSystem` places each one at round start
on every Lattice map, on a random bearing in the last band and clear of other grids (`wgCodaSite` prototypes in
`Resources/Prototypes/_WG/CodaSites/sites.yml`; admins: `wgcodasite place|where`). `Docs/_WG/CodaSites/DESIGN.md` has
the design and the decisions taken.

**Mercy.**
- **The Lighthouse**'s lamp sweeps a beam round the tower and blinks on radar up to 40 km off. Its keeper gives each
  visitor, once a round, a flare and a warm cup that calms 25 Drift. It shelters (a station anchor, `WGLatticeShelter`, no hazards) and calls "safe harbour" on common
  every ten minutes. Its keeper, in the Divine Archer garb and an Antique Short Cloak, keeps a round from the lounge's
  tables and machines to the tree under the lamp, the lanterns, the office, the scopes, the anchors, a dock and the
  bunks, sometimes asks after a dead player by name, and stands over anyone who wakes aboard.
  - **Its map is only walls and fittings.** `PrepareLighthouse` (`WGCodaSiteSystem.Lighthouse.cs`) makes whatever is
    drawn into the Lighthouse as it is placed: self-powered, aired, protected from tile and RCD work, a relay anchor
    swapped for a station's own, and the keeper set down in the middle if the map has none. The lamp burns over the
    middle of the grid. `RoundReach` reports which of the keeper's stops a redrawn map still lets him walk to.
  - **Its rules:** nobody takes its anchors or its stabiliser, and nobody harms the keeper or pulls at his clothes.
    The anchors and stabiliser can't be damaged there by anything. Putting a tool to one, unanchoring it or pulling at
    the keeper's clothes sends the player straight to the Field of Dreams (`Content.Server/_WG/FieldOfDreams`). Harm
    (to the keeper, or to an anchor) is answered with a warning the first time and the Field after that, and whoever
    is inside a mech or vehicle answers for what it does. The Field keeps any exotic matter and Coda goods they carry.
  - **Arrivals:** when a ship docks, the keeper leaves his round and comes to that dock to meet it.
- **The Last Anchor** can be fed power cells (a minute each) or exotic matter (three) to hold longer, or to catch
  again while failing. It holds for three minutes and fails for one by cutting its own power, and its lights that were
  burning go out with it and come back when it catches. While it fails, players within 2 km take Drift. Examining it says how long it has left. Its tender (Hale) keeps
  a round of the core, the store and his cot, runs to the core when it lets go, thanks whoever feeds it, and gives a
  piece of exotic matter to anyone who has fed it three times.
- **The Hospice** is the planetside hospital, sealed against space with reinforced walls round its edge and a docking airlock on each side, its beds made
  into cots. An attendant speaks to each healed patient, who is marked and followed by whispers for a while. Its cots heal whoever lies on one, fully, for 25 Drift, and the third visit brings the Choir's song.

  A cabinet of charts lists everyone mended this round and how often. Nobody is fought there: whoever harms an
  attendant is put to sleep for 25 s and laid on the nearest empty cot, which mends them like anyone else and counts
  as a visit. The hospital map's punk gang and its leader's ghost role are cleared out when the Hospice is set up.

**Fear.**
- **The Orchard's vines** creep towards anyone near and snare anyone who stands still among them for four seconds; cutting one drops its hanged bodies as Remade.
- **The Graveyard Field's rocks** carry the round's dead (`WGCodaSiteSystem.DeadThisRound`); breaking a named one
  gives the nearest player its Drift, while tending one calms 10 Drift, once per grave.
- **The Waiting Room's board** calls a number every three minutes, spiking that player's Drift, until it's broken.
- **The Broadcast Tower** records the Common channel (never secure channels) and words spoken aloud at its mast
  (never a whisper, which is also how anything said into a radio is spoken), and
  replays them twenty minutes late as if on Common, with a speaker's name swapped and the numbers changed, until its
  mast is broken. Only players in the Coda's hazard bands receive the replays, each as they would have heard it off
  the air: a message in a language they don't have comes through as its sound, not its words.

**People.** The keeper, the Hospice's two attendants (Sister Maren and Orderly Tobin) and the Echo's figures each carry a
`WGCodaRoutine` (`WGCodaSiteSystem.Routine.cs`): a round of stops kept in order, each beside a piece of furniture, at
their own post or a few steps off it, with something they are seen doing there and something to say. They only move
while a player is within 28 tiles.
- **Talk:** lines for each stop, a greeting by name for each new visitor, a word for the wounded, names from this
  round, exchanges between the two attendants, and answers by topic to what visitors say aloud near the keeper and the
  attendants. Every line and every topic's words are in `codasites.ftl`; a prefix's lines are numbered from 1 and found
  by the system, so adding one needs no code.
- **Conversation:** whoever is nearest answers what a visitor says within four tiles. In order: someone from this
  round named in it, a yes or no to a question it just asked, the topic whose words and phrases fit best (73 for the
  keeper, from the tea to who raised the Lattice), "why?" or "go on" for more of the last topic, and otherwise a vague
  word if it was the one spoken to. Each visitor hears a topic's lines in order, so asking again goes further, and it
  stops its round to talk. Only the living count: ghosts and admin observers are never greeted, answered, named or
  woken for.
- **Where they may go:** they walk tile to tile over floor with floor on all four sides and nothing solid on it, and
  through inside doors that open to a push. Never a hull-edge tile, lattice, a docking airlock, or a door that is
  bolted, welded or without power (the Echo's airlocks are dead, so its figures keep to the rooms they stand in).
  Where an airlock and a firelock share a tile, both have to let them through, and both are opened.
- **Never in a wall, never in space:** anyone mapped or spawned on a blocked tile is moved to the nearest clear floor
  (the Echo's figures, the attendants, the Waiting Room's figure and the keeper over a sleeper are all placed that way).
  Anyone off their grid or over space, dragged or thrown, is put back at the last stop they reached, as is anyone who
  can't find a way three stops running.
- **The Echo's figures** come in twelve trades (`WGEchoFigure*`: dockmaster, clerk, teller, shopper, barkeep, cook,
  medic, engineer, officer, janitor, traveller, announcer), each dressed for it and stood where a machine it would have
  used was stripped out (`posts`), facing where it was. They don't turn to visitors.
- The keeper's and the attendants' clothes can't be taken off them; the Echo's crumble like everything else aboard.

More of each, beyond its one mechanic (`WGCodaSiteSystem.Depth.cs`):
- **The Orchard** bears fruit beside its vines while someone is there, up to six at once. Eaten (used in the hand) one
  calms 15 Drift, and every root sends its vines out a fifth faster for the rest of the round. Its gardener tends the
  vines and the hanged and is never snared.
- **The Graveyard Field** takes offerings: one of any stack, or food, used on a named grave is gone, calms the giver
  5 Drift the first time at each grave, and the dead player is told what was left. A blank stone now and then shows
  the reader's own name. Its gravedigger goes from stone to stone and speaks of this round's dead.
- **The Waiting Room** has a clerk. Once a player's number has been called they can come to the desk and be seen
  (use an empty hand on the clerk): they lose their ticket for good and 20 Drift with it.
- **The Broadcast Tower** has a cut-off switch: thrown, the mast sends nothing for ten minutes and whatever falls due
  then is lost; it won't move again for half an hour. Its operator mutters the opening words of real messages the
  mast has heard.
- **The Echo** makes announcements from the ceiling naming someone from this round, every few minutes, to whoever is
  aboard; and every six to twelve minutes each figure stops and turns to the nearest player. Anything made aboard
  after it decayed (steel from a dismantled wall) is Echo matter too and crumbles when taken off; anything brought
  aboard is marked as foreign and left alone, as are rounds and casings on the deck, and part of a stack is whatever
  the stack it was split from was.
- **The Echo's decay** (`WGCodaSiteSystem.Echo.cs`): once placed, its machines, trade chutes, traders and ghost roles
  are stripped out (so it is no market and posts no deliveries), most bulbs are dead
  and the rest flicker, flesh takes root, windows crack, docks stand open and debris lies about. Figures stand where
  the consoles were and say visitors' words back a few minutes late and not quite right; noticeboards carry this
  round's dead as old news; a dead anchor twitches when a real one falls; and Drift builds while aboard.

The Last Anchor, Waiting Room, Broadcast Tower, Graveyard and Orchard maps are written by
`Tools/_WG/CodaSites/sites.py` from floor plans in text; run it again after changing one. Each has its resident drawn
in. `Summon` calls any resident off their round to stand by something and say a line (the keeper to a dock, the tender
to the failing core).

Every site's grid music is silence (`WGCodaSilence`), so no fallback music plays aboard. Shared stone, glass, light and clutter (`shared.yml`, `tiles.yml`) and what keeps a site standing (`WGCodaGridSystem`:
self-power, air that never drains, a hull that heals) are here too. A destroyed hull piece grows back as flesh after
a minute and hardens fifteen seconds later; the flesh takes whatever the piece broke down into (a wall's girder), and
only something solid that wasn't mapped on that tile, or anyone standing there, holds it off. The art comes from `its generator (draw_art.py, kept outside the repo)`, and tested by
`CodaSitesTest`.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/CodaSites/WGCodaGridComponents.cs`](WGCodaGridComponents.cs)
- [`Content.Server/_WG/CodaSites/WGCodaGridSystem.cs`](WGCodaGridSystem.cs)
- [`Content.Server/_WG/CodaSites/WGCodaRoutineComponent.cs`](WGCodaRoutineComponent.cs)
- [`Content.Server/_WG/CodaSites/WGCodaSiteCommand.cs`](WGCodaSiteCommand.cs)
- [`Content.Server/_WG/CodaSites/WGCodaSiteComponents.cs`](WGCodaSiteComponents.cs)
- [`Content.Server/_WG/CodaSites/WGCodaSiteSystem.cs`](WGCodaSiteSystem.cs)
- [`Content.Server/_WG/CodaSites/WGCodaSiteSystem.Depth.cs`](WGCodaSiteSystem.Depth.cs)
- [`Content.Server/_WG/CodaSites/WGCodaSiteSystem.Echo.cs`](WGCodaSiteSystem.Echo.cs)
- [`Content.Server/_WG/CodaSites/WGCodaSiteSystem.Fear.cs`](WGCodaSiteSystem.Fear.cs)
- [`Content.Server/_WG/CodaSites/WGCodaSiteSystem.Lighthouse.cs`](WGCodaSiteSystem.Lighthouse.cs)
- [`Content.Server/_WG/CodaSites/WGCodaSiteSystem.Refine.cs`](WGCodaSiteSystem.Refine.cs)
- [`Content.Server/_WG/CodaSites/WGCodaSiteSystem.Routine.cs`](WGCodaSiteSystem.Routine.cs)

### Shared

- [`Content.Shared/_WG/CodaSites/WGCodaSiteCVars.cs`](../../../Content.Shared/_WG/CodaSites/WGCodaSiteCVars.cs)
- [`Content.Shared/_WG/CodaSites/WGCodaSitePrototype.cs`](../../../Content.Shared/_WG/CodaSites/WGCodaSitePrototype.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/CodaSites/CodaSitesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CodaSites/CodaSitesTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/CodaSites/entities.yml`](../../../Resources/Prototypes/_WG/CodaSites/entities.yml)
- [`Resources/Prototypes/_WG/CodaSites/shared.yml`](../../../Resources/Prototypes/_WG/CodaSites/shared.yml)
- [`Resources/Prototypes/_WG/CodaSites/sites.yml`](../../../Resources/Prototypes/_WG/CodaSites/sites.yml)
- [`Resources/Prototypes/_WG/CodaSites/tiles.yml`](../../../Resources/Prototypes/_WG/CodaSites/tiles.yml)

### Localization

- [`Resources/Locale/en-US/_WG/CodaSites/codasites.ftl`](../../../Resources/Locale/en-US/_WG/CodaSites/codasites.ftl)

### Textures

- [`Resources/Textures/_WG/CodaSites/Decor/bones.rsi/`](../../../Resources/Textures/_WG/CodaSites/Decor/bones.rsi/)
- [`Resources/Textures/_WG/CodaSites/Decor/hanging.rsi/`](../../../Resources/Textures/_WG/CodaSites/Decor/hanging.rsi/)
- [`Resources/Textures/_WG/CodaSites/Lighting/brazier.rsi/`](../../../Resources/Textures/_WG/CodaSites/Lighting/brazier.rsi/)
- [`Resources/Textures/_WG/CodaSites/Lighting/candle.rsi/`](../../../Resources/Textures/_WG/CodaSites/Lighting/candle.rsi/)
- [`Resources/Textures/_WG/CodaSites/Lighting/candle_stand.rsi/`](../../../Resources/Textures/_WG/CodaSites/Lighting/candle_stand.rsi/)
- [`Resources/Textures/_WG/CodaSites/Lighting/lantern_post.rsi/`](../../../Resources/Textures/_WG/CodaSites/Lighting/lantern_post.rsi/)
- [`Resources/Textures/_WG/CodaSites/Lighting/wall_torch.rsi/`](../../../Resources/Textures/_WG/CodaSites/Lighting/wall_torch.rsi/)
- [`Resources/Textures/_WG/CodaSites/Structures/stained_glass.rsi/`](../../../Resources/Textures/_WG/CodaSites/Structures/stained_glass.rsi/)
- [`Resources/Textures/_WG/CodaSites/ticket_dispenser.rsi/`](../../../Resources/Textures/_WG/CodaSites/ticket_dispenser.rsi/)
- [`Resources/Textures/_WG/CodaSites/Tiles/attributions.yml`](../../../Resources/Textures/_WG/CodaSites/Tiles/attributions.yml)
- [`Resources/Textures/_WG/CodaSites/Tiles/rough.png`](../../../Resources/Textures/_WG/CodaSites/Tiles/rough.png)
- [`Resources/Textures/_WG/CodaSites/Tiles/stone.png`](../../../Resources/Textures/_WG/CodaSites/Tiles/stone.png)
- [`Resources/Textures/_WG/CodaSites/Tiles/wood.png`](../../../Resources/Textures/_WG/CodaSites/Tiles/wood.png)
- [`Resources/Textures/_WG/CodaSites/transmitter.rsi/`](../../../Resources/Textures/_WG/CodaSites/transmitter.rsi/)
- [`Resources/Textures/_WG/CodaSites/waiting_board.rsi/`](../../../Resources/Textures/_WG/CodaSites/waiting_board.rsi/)
- [`Resources/Textures/_WG/CodaSites/Walls/stone_wall.rsi/`](../../../Resources/Textures/_WG/CodaSites/Walls/stone_wall.rsi/)

### Audio

- [`Resources/Audio/_WG/CodaSites/attributions.yml`](../../../Resources/Audio/_WG/CodaSites/attributions.yml)
- [`Resources/Audio/_WG/CodaSites/silence.ogg`](../../../Resources/Audio/_WG/CodaSites/silence.ogg)

### Maps

- [`Resources/Maps/_WG/CodaSites/broadcast_tower.yml`](../../../Resources/Maps/_WG/CodaSites/broadcast_tower.yml)
- [`Resources/Maps/_WG/CodaSites/graveyard.yml`](../../../Resources/Maps/_WG/CodaSites/graveyard.yml)
- [`Resources/Maps/_WG/CodaSites/last_anchor.yml`](../../../Resources/Maps/_WG/CodaSites/last_anchor.yml)
- [`Resources/Maps/_WG/CodaSites/lighthouse.yml`](../../../Resources/Maps/_WG/CodaSites/lighthouse.yml)
- [`Resources/Maps/_WG/CodaSites/orchard.yml`](../../../Resources/Maps/_WG/CodaSites/orchard.yml)
- [`Resources/Maps/_WG/CodaSites/waiting_room.yml`](../../../Resources/Maps/_WG/CodaSites/waiting_room.yml)

### Tools

- [`Tools/_WG/CodaSites/sites.py`](../../../Tools/_WG/CodaSites/sites.py)

### Docs

- [`Docs/_WG/CodaSites/DESIGN.md`](../../../Docs/_WG/CodaSites/DESIGN.md)

## Non-modular edits

None.

<!-- WOLFGATE-GENERATED END -->
