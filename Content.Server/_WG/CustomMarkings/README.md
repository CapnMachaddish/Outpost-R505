# CustomMarkings

Markings players draw themselves. The Custom markings card on the creator's Markings tab shows the player's
markings as tiles: click one to wear it or take it off, right click it to edit it, or press Draw new. Its button
opens the library, which also imports and exports PNGs. A character wears up to eight, and
one drawing in each underwear slot on top of those. A marking is
four 32x32 facings and a placement, which sets its depth: behind the body, on the skin, on the hands and feet, over
the hair and ears, in an underwear slot or over everything. It draws anywhere in its frame, unless `wg.custom_markings.body_reach` holds it
to the wearer's body and other markings, such as a tail or ears, and two pixels around them. Underwear is always held
to the body, so none of it shows past the clothes over it.

A marking can be animated: up to 32 frames, each shown for a time of its own, played round or back and forth
(ping-pong). The editor's frame strip picks a frame by clicking and moves it by dragging; the editor can also
reverse frames, give them all one time, play them and show the frame before faintly over the one being drawn
(onion skin). And a marking can erase parts of the body under it, so that what is drawn
takes the body's place instead of lying on top of it. And its pixels can glow: they are drawn unshaded, so they
stay bright in the dark while the rest of the marking is lit like the body.

The library shows each marking on the character from all four sides, as it will look, with its name, placement and
icon actions. Markings are drawn in the character studio (`CharacterStudio`), which switches over the canvas
between three layers: Drawing, Erase body and Glow. The tools (pencil, eraser, fill, pick colour), mirror
drawing, side mirroring (a stroke on one side view is drawn flipped on the other) and the facing operations (move, flip, copy to the other side, clear) act on the layer picked; in the
Glow layer the canvas is darkened as in the dark so only what glows shows, outlined. A line under the canvas says
what the tool does. Shortcuts: Ctrl+Z, Ctrl+Y (or Ctrl+Shift+Z), B, E, F and I for the tools, 1 to 3 for the
layers, M for mirror drawing, S for side mirroring, [ and ] for frames, Space to play; Shift+click draws a line from the last stroke and
Alt+click picks a colour with any tool. The tools and the view options sit left of the canvas, the colours, with the
ones already used in the marking, to its right. A disabled button says why in its tooltip. The
colour picker reads a drawn pixel or, where there is none, the body under it, which `CustomMarkingBodySampler`
renders to a small target and copies back. Both windows sit on a solid backdrop, as the skin's glass panel is
unreadable over the creator. The icons are drawn by `Tools/_WG/CustomMarkings/gen_editor_icons.py`.

Art is drawn on a 32 or a 64 canvas (`CustomMarkingArt.Size`, the `canvas` column); 32 art is stored and hashed as it
was before canvases had a size. The studio offers 64 only for new art, while the character wears a 64 custom body
(BodyRig), and 64 art is only drawn on a character wearing one. On a custom body the body's parts own the art, in
each facing's draw order, so a lost part takes its art along (`CustomMarkingSystem.BodyRig.cs`). The layers sit
under `behind`, over `body` and under the jumpsuit, with the hair, or over `front`, by placement. 32 art lies in the
human frame, and 32 art on the hair moves with the hair anchor. Erase masks are ignored there, and the studio has no
Erase body layer for such a character.

Art is stored once per drawing, under a hash of its pixels, and of its frame times, erase mask and glow when it has them,
and sent to a client the first time it sees that hash. A character's profile lists what it wears as hash and
placement pairs, so a saved character keeps its markings when the library entry is changed or deleted; changing an
entry updates the character open in the creator.

A marking can have another placement in each facing (`CustomMarkingSides`, Set each view in the studio), such as ears
under the hair from the front and over it from the sides. Those facings go above the placement's lowest byte in the same
number, in the profile and in the library, so no column was added and a build that reads the byte alone draws all four as
the front. Underwear is placed alike on every side. `CustomMarkingRules.Clean` checks the sides of a profile on the
server and `CustomMarkingSides.Pack` those of a library entry. Facings that share a placement share a layer.

A library entry belongs to one character (its profile slot, `WolfgateCustomMarking.Slot`) or to all of them (null).
A new marking belongs to the character it was drawn for; the library's All characters toggle shares it or takes it
back (`CustomMarkingScopeEvent`). The creator offers a character only its own and the shared entries
(`CustomMarkingEntry.OfferedTo`); one not saved yet sees only the shared ones. Deleting a character shares its
entries, so no drawing is lost. Both kinds count towards the one library limit.

Entry points: the server `CustomMarkingSystem` (library, saving, art requests, admin controls), the client
`CustomMarkingSystem` (fetches art, draws the layers), `CustomMarkingResources` (fetched art as in-memory RSIs),
`CustomMarkingQuickList` and `CustomMarkingLibraryWindow` (creator UI), `CustomMarkingCanvas` and
`CustomMarkingFrameStrip` (what the studio draws on), `CustomMarkingArt`,
`CustomMarkingErase` and `CustomMarkingRules` (the art, its erase and glow masks and the limits, shared).

Admin: saving new art is logged under the Identity log type with its hash. The Remove custom markings verb takes
them off a live character. The Block custom markings verb, or `custommarkingblock <hash> [true/false]`, blocks the
art itself: it comes off every body, is no longer sent to anyone and can't be saved again. A client that was told
art is blocked only asks for it again after reconnecting, so a lifted block shows from then. CVars:
`wg.custom_markings.enabled`, `wg.custom_markings.max_worn`, `wg.custom_markings.library_limit`,
`wg.custom_markings.max_frames` (1 allows only still markings), `wg.custom_markings.body_reach` (off by default;
on, markings are cut to the wearer's outline), `wg.custom_markings.erase_body` (off, masks are
dropped from what is saved and those already saved are not applied), `wg.custom_markings.glow` (off, glow is
dropped from what is saved and art already saved is drawn lit), `wg.custom_markings.daily_art_limit` (most
new drawings a player may store in a day, 0 for no limit, the default) and `wg.custom_markings.unused_art_days` (how long art
nothing uses is kept, 0 to keep it forever).

## How it fits together

- Clients upload raw pixels, never an image file, so the server parses nothing a player made. It checks the size,
  hashes the pixels and encodes the PNG itself. Frame times and the erase mask come as plain numbers and bits,
  checked the same way.
- An imported PNG saved in another colour space is brought to sRGB as it is read (`CustomMarkingColorSpace`): an
  HDR or wide-gamut cICP tag, a matrix-shaper ICC profile (Display P3, Adobe RGB, Rec. 2020, linear) or a gamma.
  ImageSharp ignores all three, so such art used to look washed out. Profiles built on lookup tables are read as is.
- The worn list rides on `HumanoidAppearanceComponent`, so anything that copies an appearance (cloning, polymorphs)
  copies the markings. Blocked art isn't filtered there; it is simply never sent.
- The client can't build an RSI in memory, so art is written into a mounted `MemoryContentRoot` as a `meta.json`
  and a PNG, and loads through the resource cache like a shipped sprite. The layers are rebuilt after every
  humanoid marking rebuild (`HumanoidMarkingsAppliedEvent`), each just under the first layer that draws over its
  placement.
- Sprites made from art (cut, moved with a body's frames and loops, glowing) and drafts are loaded outside the resource
  cache, which never drops anything (`CustomMarkingSystem.Made.cs`). Past 512, the ones not shown for the longest go
  with their click maps, but none a body shows or goes back to; one that went is made again when it is next shown.
- With `body_reach` on, a marking only shows on the wearer's body, on the sprites of the markings the body shows
  (a tail, ears, hair) and on a two-pixel margin around them. Off, it shows everywhere except on hidden parts. Each of its pixels belongs to what it lies on, the margin to the nearest
  of them (`CustomMarkingSections`); a pixel on the body belongs to the body part, whatever else is drawn there.
  Every client cuts the art to the wearer's own outline as it draws (`CustomMarkingSystem.Limbs.cs`), so the limit
  holds whatever a player uploads. A hidden body part, such as a lost limb, takes its pixels along, and a marking
  that is hidden, a tail under a hardsuit say, is out of reach while it is. Art that already fits is drawn as it
  is. The editor only lets you draw within reach of the character shown, darkens the rest and outlines the edge.
  A severed limb doesn't carry the art, and neither does a transplant.
- Underwear art is cut the same way whatever `body_reach` is, to the body alone: no margin, and nothing on a tail
  (`CustomMarkingSections.Trim`). It is left whole while the viewer sees anatomy under the wearer's clothes, as that
  can reach past the body.
- While a body shows socks, ready-made or drawn, art on the hands and feet is split: what lies on the feet and legs is
  a layer just under the socks, and the rest stays over the hands (`CustomMarkingSystem.GetLegsIndex`).
- An animated marking is one RSI state with a delay for each frame: its sheet holds every frame, laid out as an
  RSI lays them (`CustomMarkingArt.ToPng`), and the sprite layer runs through them like any animated sprite. A
  frame shows for 0.02 to 10 seconds. The times are stored beside the sheet, as an exported PNG can't hold them,
  and neither can it hold the erase mask. Ping-pong is the top bit of the last stored time; an RSI can only start
  over, so the client stores a second sheet with the way back drawn out (`CustomMarkingArt.Played`) for the sprite
  and keeps the drawn one for the editor.
- Erasing never changes the body's own sprites. Each layer the mask touches is drawn through a shader that drops
  the masked pixels (`erase.swsl`), fed by a layer that holds the mask and isn't drawn itself, the way clothing is
  fitted to a species with a displacement map (`CustomMarkingSystem.Erase.cs`). It applies to the body's parts, its
  eyes and the sprites of its markings; clothing is not a body layer, so nothing worn is ever erased. A layer that
  already has a shader of its own, other than unshaded, is left whole.
- Erasing must leave a body in sight, or a marking would make its wearer invisible. In each facing, at least half
  of the body's pixels have to stay or be drawn over solidly by the markings shown on it
  (`CustomMarkingErase.LeavesEnough`); otherwise nothing is erased at all. Like the reach limit, every client
  checks this for the wearer's own body as it draws, and the editor says so as it happens.
- The engine hands a mask to a layer's shader once per draw, set to the facing drawn, and a shader's settings only
  reach the screen when the frame's drawing is sent off. So one body drawn twice in one pass from two sides would
  show one side's mask on both, the same limit displacement maps have. The creator shows one side at a time, and
  the editor's canvases draw the layers themselves, each with a mask and shader of its own
  (`CustomMarkingEraseBrush`). `CustomMarkingShaderBrush` does the same for layers a displacement map reshapes, such as
  leg markings on digitigrade legs and underwear on a custom body.
- A library holds 24 entries, but every redraw of an entry stores a new row of art and leaves the old one, since a
  saved character lists its art by hash and must keep it when the entry changes. Two things bound what that adds
  up to. A server can cap how many new drawings a player stores in a day (`wg.custom_markings.daily_art_limit`,
  off by default); a drawing the server already holds adds no row and is always allowed. And as the server starts, with no round on and so no
  body wearing anything, it looks for art that no library holds and no saved character wears
  (`PurgeUnusedCustomMarkingArtAsync`): what it finds is noted with the time, and deleted by a later start once
  `wg.custom_markings.unused_art_days` have passed and it is still unused. Blocked art is never deleted, so a block
  holds. Until its time is out, art that has left every library can still be looked up and blocked by its hash. A
  character exported to a file and imported after that keeps its other markings but not the deleted art.
- Glow is a mask beside the art, a bit for each pixel of each facing of each frame, so an animation can glow in
  some frames and not others. It belongs to the pixel it is on: recolouring keeps it, clearing a pixel drops it,
  and moving, flipping and copying a facing or reordering frames take it along. Each client splits the art as it
  cuts it to the body: the lit pixels are one layer and the glowing ones another, just over it, drawn with the
  `unshaded` shader. Unshaded only ignores the darkness; it casts no light. An exported PNG loses the glow, as it
  loses the erase mask. Art that doesn't glow keeps the hash it had before glow existed; glowing art hashes that
  hash again with its mask.
- Round replays don't record the art: a replay shows the bodies without their custom markings.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Server

- [`Content.Server/_WG/CustomMarkings/CustomMarkingBlockCommand.cs`](CustomMarkingBlockCommand.cs)
- [`Content.Server/_WG/CustomMarkings/CustomMarkingSaveResult.cs`](CustomMarkingSaveResult.cs)
- [`Content.Server/_WG/CustomMarkings/CustomMarkingStoredArt.cs`](CustomMarkingStoredArt.cs)
- [`Content.Server/_WG/CustomMarkings/CustomMarkingSystem.cs`](CustomMarkingSystem.cs)
- [`Content.Server/_WG/CustomMarkings/ServerDbBase.CustomMarkings.cs`](ServerDbBase.CustomMarkings.cs)
- [`Content.Server/_WG/CustomMarkings/ServerDbManager.CustomMarkings.cs`](ServerDbManager.CustomMarkings.cs)

### Shared

- [`Content.Shared/_WG/CustomMarkings/CustomMarking.cs`](../../../Content.Shared/_WG/CustomMarkings/CustomMarking.cs)
- [`Content.Shared/_WG/CustomMarkings/CustomMarkingArt.cs`](../../../Content.Shared/_WG/CustomMarkings/CustomMarkingArt.cs)
- [`Content.Shared/_WG/CustomMarkings/CustomMarkingCVars.cs`](../../../Content.Shared/_WG/CustomMarkings/CustomMarkingCVars.cs)
- [`Content.Shared/_WG/CustomMarkings/CustomMarkingErase.cs`](../../../Content.Shared/_WG/CustomMarkings/CustomMarkingErase.cs)
- [`Content.Shared/_WG/CustomMarkings/CustomMarkingMessages.cs`](../../../Content.Shared/_WG/CustomMarkings/CustomMarkingMessages.cs)
- [`Content.Shared/_WG/CustomMarkings/CustomMarkingRules.cs`](../../../Content.Shared/_WG/CustomMarkings/CustomMarkingRules.cs)
- [`Content.Shared/_WG/CustomMarkings/CustomMarkingSections.cs`](../../../Content.Shared/_WG/CustomMarkings/CustomMarkingSections.cs)
- [`Content.Shared/_WG/CustomMarkings/CustomMarkingSides.cs`](../../../Content.Shared/_WG/CustomMarkings/CustomMarkingSides.cs)
- [`Content.Shared/_WG/CustomMarkings/HumanoidAppearanceComponent.CustomMarkings.cs`](../../../Content.Shared/_WG/CustomMarkings/HumanoidAppearanceComponent.CustomMarkings.cs)
- [`Content.Shared/_WG/CustomMarkings/HumanoidCharacterProfile.CustomMarkings.cs`](../../../Content.Shared/_WG/CustomMarkings/HumanoidCharacterProfile.CustomMarkings.cs)
- [`Content.Shared/_WG/CustomMarkings/SharedHumanoidAppearanceSystem.CustomMarkings.cs`](../../../Content.Shared/_WG/CustomMarkings/SharedHumanoidAppearanceSystem.CustomMarkings.cs)

### Client

- [`Content.Client/_WG/CustomMarkings/CustomMarkingColorSpace.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingColorSpace.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingPng.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingPng.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingResources.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingResources.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingSketch.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingSketch.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingSystem.BodyRig.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingSystem.BodyRig.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingSystem.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingSystem.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingSystem.Drafts.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingSystem.Drafts.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingSystem.Erase.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingSystem.Erase.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingSystem.Library.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingSystem.Library.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingSystem.Limbs.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingSystem.Limbs.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingSystem.Made.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingSystem.Made.cs)
- [`Content.Client/_WG/CustomMarkings/CustomMarkingSystem.ShaderFeeds.cs`](../../../Content.Client/_WG/CustomMarkings/CustomMarkingSystem.ShaderFeeds.cs)
- [`Content.Client/_WG/CustomMarkings/HumanoidProfileEditor.CustomMarkings.cs`](../../../Content.Client/_WG/CustomMarkings/HumanoidProfileEditor.CustomMarkings.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingBodySampler.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingBodySampler.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingCanvas.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingCanvas.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingCloseWindow.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingCloseWindow.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingEraseBrush.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingEraseBrush.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingFrameStrip.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingFrameStrip.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingIconButton.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingIconButton.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingLibraryWindow.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingLibraryWindow.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingPlacementNames.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingPlacementNames.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingQuickList.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingQuickList.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingSampling.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingSampling.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingShaderBrush.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingShaderBrush.cs)
- [`Content.Client/_WG/CustomMarkings/UI/CustomMarkingWindow.cs`](../../../Content.Client/_WG/CustomMarkings/UI/CustomMarkingWindow.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingBodyEraseTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingBodyEraseTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingBodyRigTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingBodyRigTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingHairTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingHairTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingLibraryTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingLibraryTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingLimbsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingLimbsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingMadeTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingMadeTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingOverHatTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingOverHatTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingPingPongTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingPingPongTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingReshapedTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingReshapedTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingSidesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingSidesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingSpeciesTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingSpeciesTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingUnderwearTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingUnderwearTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingVisualsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingVisualsTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingWindowsTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CustomMarkings/CustomMarkingWindowsTest.cs)

### Unit tests

- [`Content.Tests/_WG/CustomMarkings/CustomMarkingAnimationTest.cs`](../../../Content.Tests/_WG/CustomMarkings/CustomMarkingAnimationTest.cs)
- [`Content.Tests/_WG/CustomMarkings/CustomMarkingArtTest.cs`](../../../Content.Tests/_WG/CustomMarkings/CustomMarkingArtTest.cs)
- [`Content.Tests/_WG/CustomMarkings/CustomMarkingCanvasTest.cs`](../../../Content.Tests/_WG/CustomMarkings/CustomMarkingCanvasTest.cs)
- [`Content.Tests/_WG/CustomMarkings/CustomMarkingColorSpaceTest.cs`](../../../Content.Tests/_WG/CustomMarkings/CustomMarkingColorSpaceTest.cs)
- [`Content.Tests/_WG/CustomMarkings/CustomMarkingEraseTest.cs`](../../../Content.Tests/_WG/CustomMarkings/CustomMarkingEraseTest.cs)
- [`Content.Tests/_WG/CustomMarkings/CustomMarkingGlowTest.cs`](../../../Content.Tests/_WG/CustomMarkings/CustomMarkingGlowTest.cs)
- [`Content.Tests/_WG/CustomMarkings/CustomMarkingRulesTest.cs`](../../../Content.Tests/_WG/CustomMarkings/CustomMarkingRulesTest.cs)
- [`Content.Tests/_WG/CustomMarkings/CustomMarkingSamplingTest.cs`](../../../Content.Tests/_WG/CustomMarkings/CustomMarkingSamplingTest.cs)
- [`Content.Tests/_WG/CustomMarkings/CustomMarkingSectionsTest.cs`](../../../Content.Tests/_WG/CustomMarkings/CustomMarkingSectionsTest.cs)
- [`Content.Tests/_WG/CustomMarkings/CustomMarkingSketchTest.cs`](../../../Content.Tests/_WG/CustomMarkings/CustomMarkingSketchTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/CustomMarkings/shaders.yml`](../../../Resources/Prototypes/_WG/CustomMarkings/shaders.yml)

### Localization

- [`Resources/Locale/en-US/_WG/CustomMarkings/custom-markings.ftl`](../../../Resources/Locale/en-US/_WG/CustomMarkings/custom-markings.ftl)

### Textures

- [`Resources/Textures/_WG/CustomMarkings/editor.rsi/`](../../../Resources/Textures/_WG/CustomMarkings/editor.rsi/)
- [`Resources/Textures/_WG/CustomMarkings/erase.swsl`](../../../Resources/Textures/_WG/CustomMarkings/erase.swsl)
- [`Resources/Textures/_WG/CustomMarkings/erase_unshaded.swsl`](../../../Resources/Textures/_WG/CustomMarkings/erase_unshaded.swsl)

### Tools

- [`Tools/_WG/CustomMarkings/gen_editor_icons.py`](../../../Tools/_WG/CustomMarkings/gen_editor_icons.py)

## Non-modular edits

- [`Content.Client/Clickable/ClickMapManager.cs`](../../../Content.Client/Clickable/ClickMapManager.cs)
  - exact opacity of one pixel, to split a marking along limb outlines
  - see ClickMapManager.IsOpaque.
- [`Content.Client/Humanoid/HumanoidAppearanceSystem.cs`](../../../Content.Client/Humanoid/HumanoidAppearanceSystem.cs): the doll wears the profile's custom markings
- [`Content.Client/Lobby/LobbyUIController.cs`](../../../Content.Client/Lobby/LobbyUIController.cs): its own markings go to every character
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml)
  - the access xmlns on the root tag below is for the wrapped hint.
  - the drawing library's card; it scrolls so that its hint wraps beside the preview
- [`Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs`](../../../Content.Client/Lobby/UI/HumanoidProfileEditor.xaml.cs): its tiles face that way too
- [`Content.Server.Database/Model.cs`](../../../Content.Server.Database/Model.cs)
  - player-drawn marking art and each player's library of it
  - a library entry points at its art, which outlives it
  - the custom markings worn, as hash:placement pairs; empty for none.
- [`Content.Server/Database/ServerDbBase.cs`](../../Database/ServerDbBase.cs)
  - partial, so the module's queries sit in its own folder
  - its own markings go to every character
- [`Content.Server/Database/ServerDbManager.cs`](../../Database/ServerDbManager.cs): partial, so the module's queries sit in its own folder
- [`Content.Shared/Content.Shared.csproj`](../../../Content.Shared/Content.Shared.csproj): encodes marking art as PNG on the server and in the editor
- [`Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs`](../../../Content.Shared/Humanoid/SharedHumanoidAppearanceSystem.cs)
  - copies wear the same custom markings
  - the profile's custom markings
- [`Content.Shared/Preferences/HumanoidCharacterProfile.cs`](../../../Content.Shared/Preferences/HumanoidCharacterProfile.cs)

<!-- WOLFGATE-GENERATED END -->
