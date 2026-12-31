# Custom bodies: design

For the agent implementing this. Read `AGENTS.md` first; everything here follows its rules. The module is `BodyRig`.

`Docs/_WG/CharacterStudio/DESIGN.md` replaces "The builder" and the part roles below. They now cover only what
is already built; this file stays the reference for baking, maps, wounds and the body-part plumbing.

## Goal

A player builds their character's body in the character creator, free and self-serve, in any shape: any number of
parts, any proportions, up to two tiles across. A body with four legs, with no limbs at all, with six arms, with a
tail in place of legs. The examples are only examples; nothing in the system may know what a "taur" is.

Clothing drawn for humans must still show on it, gameplay must follow the body (four hand parts are four hands),
and wounds must show on its parts. No per-body code, prototype, PR or client build.

Not goals:

- Engine changes. Everything here works with the shaders and sprite API that exist.
- Player-set stats. Players pick parts; what a part does is fixed by its role. Its size changes what it takes, but a
  body's limbs together take no more than a human's.
- Replacing species. Voice, languages, diet, damage modifiers and Biotype stay with the species the character has.
- Tailored clothing. A shape with no human equivalent gets clothing cut away or placed, never redrawn.
- Payment or staff approval. Limits are enforced by code, uploads are logged and admins can block art afterwards,
  as for custom markings.

## What is already known

An offline experiment (`Tools/_WG/BodyRig/rig.py`, `bodies.py`) generated displacement maps for three very different
test bodies and drew 54 real garments and ten outfits through them.

- Bodies that keep human-like parts in new numbers, sizes or positions dress well: extra arms get sleeves and
  gloves, large legs get trousers and boots.
- A part with no human equivalent crops the clothing over it cleanly.
- Stretching a shirt over a part that is nothing like a torso looks bad. Stretching rigid items (backpacks, belts)
  looks bad on any odd shape. Rigid items are therefore placed, not warped (see Anchors).
- A human drawn through its own generated maps comes out pixel-identical for every garment. Keep that as a test.

Verified by reading the code:

| Fact | Where |
|---|---|
| A displacement map is sampled with its own UVs across the garment layer's quad; red and green move the garment sample by `value - 128` garment texels; alpha 0 draws nothing | `Resources/Textures/Shaders/displacement.swsl`, `Resources/Prototypes/Shaders/displacement.yml` (`displacementSize: 127`) |
| The map is picked by the garment RSI's size from `SizeMaps`, key 32 is required, and nothing checks the map's own size | `Content.Client/DisplacementMap/DisplacementMapSystem.cs` |
| One marked line already swaps a wearer's map per slot | `Content.Client/Clothing/ClientClothingSystem.cs`, the `_legStyle.GetDisplacement` call |
| Sprite layers can't change order by facing | LegStyle README |
| Player art is stored by hash, sent to a client the first time it sees the hash, loaded as an in-memory RSI, uploaded as raw pixels, blockable by admins. Fixed at 32x32 | `Content.*/_WG/CustomMarkings` (`CustomMarkingRules.FrameSize`, `CustomMarkingResources`, `CustomMarkingSystem`) |
| A profile field can change the body at `LoadProfile` and `SpawnPlayerMob` | LegStyle (`ApplyLegStyle`), Biotype (`WGBiotypeSystem.Apply`) |
| Body parts can be attached at run time, and a body can be torn down without injury events | `SharedBodySystem.TryCreatePartSlotAndAttach`, `AttachPart`, `WgRebuildBody` |
| A hand part attached to a body adds a hand; its side comes from the part's symmetry | `Content.Server/Hands/Systems/HandsSystem.cs` (`TryAddHand`) |
| Speed is the sum of the legs' speeds over `BodyComponent.RequiredLegs`; with no legs and `RequiredLegs > 0` the mob can't stand | `SharedBodySystem.Parts.cs`, `SharedBodySystem.Body.cs` |
| In-hand sprites have their own displacement hook | `Content.Client/Hands/Systems/HandsSystem.cs` |
| There is no per-entity way to disable an inventory slot; only `SetTemplateId` | `Content.Shared/Inventory/InventorySystem.Slots.cs` |
| A humanoid's collision circle has radius 0.35 tiles | `Resources/Prototypes/Entities/Mobs/Species/base.yml` |

Step 0's questions, settled by reading the engine rather than in game:

1. **Vertical direction of a map.** Clyde gives a texture region V = (h - y) / h (`WorldTextureBoundsToUV`), and the
   shader adds `d * (1, -1)`, so a positive green moves the sample down the image. The garment is sampled at
   `(x + R - 128, y + G - 128)` in image coordinates, as the Aseprite visualizer and the experiment assume.
2. **Clothing on a 64 canvas.** A layer's quad is its texture's size over 32, centred on the layer offset, and the
   map is sampled with its own UVs from (0, 0) at the quad's bottom left to (1, 1) at its top right. A 32x32
   garment drawn at scale 2 with a 64x64 map therefore shows, at canvas pixel `p`, garment texel `p / 2 + d`: full
   sharpness anywhere on the canvas. The baker writes `d = garment pixel - floor(p / 2)`.
3. **An in-memory displacement RSI.** `"load": {"srgb": false}` in a `meta.json` is honoured by `RsiLoading`, so
   maps stored in a `MemoryContentRoot` reach the shader unchanged.

The composites go where the base part layers were: `behind` first in the sprite, `body` just under the jumpsuit
layer, `front` just under the handcuffs layer (over clothing, under restraints and effects).

## As built

Where the code differs from the plan below, and why:

- **Segments, and limbs hang from what they are drawn on.** The plan knew limbs only, so a large part that isn't one
  could only be paint. A `Segment` is a body part of its own (`BodyPartType.Segment`, `WGBodyRigSegment`): hit in the
  groin zone, wounded, cut off, with no organs. Every limb now hangs from the nearest part it is drawn on that is a
  body part, so it is lost with it; a hand or foot drawn straight on the torso still goes on an arm or leg of its
  side. The species' own limbs are moved there rather than made anew, all but hands, which are known by their slot.
  The torso and head never move, as they hold the organs; a segment either is drawn on can be hurt but nothing takes it
  off: no hit, blast, fall or machine (`WolfmedDetachAttemptEvent`, asked by `WolfmedBodySystem.TryDetachPart`), and surgeons and the autodoc don't take it off either (`BodyRigNotCoreCondition`). A body has at most `BodyRigRules.MaxSegments`, as each one takes hits the torso would. Moving the species' limbs
  leaves their sockets on the torso empty: rejuvenation leaves those alone (`BodyRigSystem.Restores`) and fits the body
  again if a limb is missing, and the synthetic HUD and chassis panel go by the limbs the body was made with.
- **Shapes that would pay.** A custom body's limbs together weigh no more than a human's in a blast or a hit with no
  aim (`WgLimbShare`), and a blast picks the kind of limb it takes before the limb, so spare limbs shield nothing. A
  body nothing carries can't be crippled and moves at `wg.body_rig.legless_speed` of its species' speed. One pair of
  cuffs binds every hand. A tail holds an arm's pain at most, a segment a leg's. The torso and head may be drawn only
  on decoration, each other and segments without abilities (`BodyRigRules.CarriesCore`), or their immunity would be any
  limb's. A targeting zone has at most four limbs of a body (`Crowded`), as many as can be aimed at by number, and a
  limb's art counts for half to one and a half times its zone's average when a hit picks one. Only pixels at least half
  opaque count as shown. `Limits.Fair` checks the first two on saving only: a body saved before is still worn, and a
  limb its torso is drawn on is lost like any.
- **One body from the spawn on.** The body used to be fitted on top of the species' once the database had answered,
  after clothes, traits and augments, each of which waited for it in its own way, and a failed read left the species'
  body for the round. Now it is at hand before the spawn (`BodyRigSystem.Load`, `GameTicker.BodyRig`) and `Apply` puts
  it on while the profile loads. A read that fails is tried again every half second and the spawn waits. The species'
  body prototype is still what the limbs are fitted to, so the torso, the head and the organs are always its own.
- **The shape counts.** `BodyRigSize` measures each facing with overlap counted once, retaining the largest
  measurements across movement frames. `CharacterSize` applies profile sliders to these dimensions or to a stock
  species baseline. Visible area sets target radius. Physical area sets mass, with a limited contribution from
  decorations. The creator and the server use the same calculations for consumption, movement and clearance.
  A larger body has a second fixture to be hit in, without a mask. Systems that give every fixture one (space wind)
  are refused at `PreventCollideEvent`. The species fixture still handles movement through doorways. A limb's
  toughness goes by its area to a
  human's, and where the arms, hands, legs and feet together pass a human's all of them are scaled down. Tails and
  segments count for nothing in that sum and are not scaled down with it. `BodyRigWearsComponent` on each part says what armour protects it, or that it is bare and none does.
- **Headless is a look.** The head of a body that draws none stays, as the brain has to be somewhere, but
  `WGLimbPlacesComponent.HidesHead` puts it in the torso: hits on either go to it as often as a head is hit with no aim
  (`WoundTargetResolver.HiddenHeadShare`), through the torso's armour, and it can't come off. With no head to hit at all,
  headless was worth more than any helmet. Only the
  slots for hats are closed: without a mask or a headset the body would suffocate or be deaf.
- **Injuries slow what does the work.** What carries the body slows it when hurt, whatever its kind, as a leg does; what
  holds an item slows work with it, along with the limbs it hangs from, instead of every arm of that side
  (`FractureEffectSystem.BodyRig`). Tails and segments break, dislocate and have tendons cut, and take splints. Those of
  a body whose torso has no bones have none.
- **What other systems make of an odd body.** A foot counts as lost, and slows, only if the body was made with it
  (`BodyRigSocketsComponent.Open`). Armour protects tails and segments, and hides their wounds, by what they
  are drawn in (`WolfmedPartArmorSystem.Worn`). A tail comes off like an arm. An artery in a tail or segment can be tied off,
  unless the torso or head is drawn on it. A body with no hands buckles itself in and out, and one made without them
  climbs out of disposal units. On low power a synthetic's arm that hangs from another is powered through it, and only
  its own hand works.
- **One surgery puts any of them back.** The ordinary reattach surgeries know one arm, leg, hand or foot of a side, and
  which part it goes on by its type, so a lost segment, tail or second left leg was lost for good. A fit notes the
  place of every limb, each part lists the ones missing from it (`BodyRigSocketsComponent`), and `WGSurgeryReattachLimb`
  puts the limb in hand into its own place, or else the first that takes one of its kind and side. The ordinary
  surgeries stay, and a limb they or anything else put in a place stands for that part as well. A stump is treated
  first, as for those. The autodoc leaves it to people.
- **Aim is fixed at the fit.** Numbers counted the limbs still on, so with one cut off, fire on it moved to the next
  unnoticed. And a quadruped's forelegs were legs only: aiming at the arms of a body that has none hit its torso, the
  largest target, and nothing disarmed it. A fit now notes every limb with its number and zones, and a zone the body
  has no limb for is that of the limbs that do its work. It is decided by the body, not by what is left of it: a human
  shape that loses an arm gives its torso, as ever, and not its other limbs.
- **Whole bodies, not part art.** A body is stored and sent as one blob (the codec in `BodyRigCodec`, PNG-packed),
  hashed with SHA-256 over its raw form. Parts used twice are stored twice; a body is at most a few hundred
  kilobytes. A library entry belongs to one character slot or to all of them, as a marking's does.
- **No extras where the slot dresses the part.** Of several parts in the same cloth the first used to have all of it
  and the others what lay right on them, so a second pair of legs wore rags. Each now wears the whole of it and reaches
  `SharedReach` for what hangs loose. In a slot with nothing for that human part, all but the first keep only their own
  pixels, so a sleeve doesn't spill over an extra hand. `rig.py` still has extras.
- **A limb borrows the other side's cloth.** In a side view a human's far leg is hidden, so a leg copying it found no
  cloth. A part of which less than three quarters finds its own takes the other side's if that does better. It never
  happens to a human's own parts, which find all of theirs.
- **Clothing hangs over segments.** A segment drawn over the limb it is on cut that limb's clothing away, so a barrel
  left half a shirt. Where both are, the pixel is the limb's in a slot that dresses it. Every other part still cuts.
- **Segments are wrapped.** `BodyRigWear.Wrap` puts a garment's cloth around a part that is no limb. Stretching the
  garment's legs over it smeared them, so only their colours are taken. `BodyRigSwatch` finds them, from the leg pixels
  of all facings: the colour most of the legs have and its shades (boots and black outlines count for less), as five
  tones, and five of a trim if the legs have a second colour well apart from it, above the boots and in three facings.
  `BodyRigFabric.Shade` gives each pixel of the part a tone when the body is baked: it is lit as if blown up from its
  outline, with an outline, a shadow under what is drawn over it and, along the flank of one that lies down in a side
  view, two rows of trim. Its own art isn't used, as the contrast in that is mostly panels and markings. A tone becomes
  a pixel of the garment that has it, in the same facing as that is all a map can move, so one ordinary map per garment
  does (`BodyRigFabric.Lay`) and neither a shader nor anything stored or sent is needed. The client makes it when the
  garment is first worn, for the standing body and for each frame of a walk or pose.
  It is what a segment wears unless told otherwise, and needs nothing of the garment but that it has legs, so a slot
  that wraps has two maps. The client takes the second (`ShortMaps`), in which the legs on wrapped parts are bare too,
  for an item whose worn states cover less than `WrapCover` of a human's legs by their click maps: coats, skirts, vests.
  Of an item with several layers only those that cover the legs are wrapped, so a light or a badge isn't cloth.
- **No RSI in the resource cache.** The engine can't drop an RSI from the cache, so baked variants are loaded with
  their own `RSIResource` and their click maps are forgotten on eviction (`ClickMapManager.BodyRig.cs`). A
  displacement layer loads a stored stand-in map by path, and the clothing hook swaps in the body's own RSI.
  At most 64 variants are kept. The files a sprite was loaded from are removed as soon as it is.
- **Copies.** A clone's limbs are fitted at `CloningEvent`, and one grown from a genetic record once the record is
  applied (`FitStored`): the record has the body itself, and a clone of somebody whose body was blocked since has none. A polymorph's are fitted when it gets its
  `PolymorphedEntityComponent`, before the items are handed over, so its mounts and extra hands take what the body
  carries. Any polymorph that copies the appearance is fitted, forced ones too. A lost limb is there again on the copy,
  as it is for other bodies.
- **Hiding the species body.** Sprite layer maps can't be listed from content, so the body hides a fixed list of
  keys (base part layers, genitals, Wolfmed overlays, damage visuals, species markings) every frame, since other
  systems show them again.
- **Anchors follow the facing.** A layer has one offset, so anchored layers are moved whenever the shown facing
  changes. The creator's preview and the studio's dolls set the sprite's own direction override, because a
  `SpriteView`'s override is invisible to systems. A view of somebody in the world, whose own facing must stay, is a
  `BodyRigSpriteView`: it has the anchors placed for the facing it shows while it draws, and puts them back.
- **Flames.** The flame layers are drawn for a human and refitted with a map of the body's own (`BodyRigFire`), kept
  with the clothing maps, so they follow the walk, poses and lost limbs. Flames are a texture, so nothing is stretched:
  each column of the body takes a column of the human's flames, with its tips at the top of that column, and what is
  left repeats. On a body shaped as a human they are as drawn. The map's shader is unshaded, as flames are.
- **Turned items.** An item turns by whole degrees about the middle of its sprite; the studio moves the anchor along so
  that it seems to turn about the middle of its art. The engine's bounds of a turned layer have room for any angle, 45
  pixels for a 32 pixel sprite, so its wearer may be drawn over someone up to 7 pixels further down.
- **Items hidden in a facing or a frame** are made layers that copy to a shader, which the engine doesn't draw, rather
  than invisible, as other systems hide and show the same layers (hair under a helmet) and would be overruled.
- **Anchors in frames** are what the frame adds, so an untouched item keeps following its part. A redrawn part isn't
  known to have moved, so its items are placed by hand. A loop's frames only have those of items its parts carry.
  Stored in version 8, written only for a body that turns an item, hides one in some facings or has anchors in frames.
- **Flipped items** are mirrored left to right about the middle of their sprite and turned after that. A frame's flip
  undoes the standing body's. They are in version 9, written only for a body that flips something or places anatomy.
- **Anatomy** (`BodyRigAnatomy`, `BodyRigSystem.Anatomy.cs`) is the organs' shipped art, drawn out on the body's canvas
  once for each frame and step it is seen in, so any part can carry it, in any facing and turned any way, and parts drawn
  over it hide it. Its anchor says the part, the side of the art that shows in each facing (a belly seen from the side
  takes the art's side view), and what it is drawn over: everything, its part, or only what is under its part. A frame
  can move, turn, flip, hide it and show another side, but not put it on another part. Where its part is drawn over
  clothing, a copy of the layer above the front composite draws it. The body holds places only, as every client gets it:
  no adult art, and nothing of the character's own shape, size or colour. Each stored anchor has a number, 0 so far, so
  that several of one organ need no other version; a body with another number isn't read.
- **Anatomy without an anchor** goes where the body suggests: breasts on the torso, the rest on the hindmost part that
  legs hang from. On an upright torso it is where a human has it. On a trunk that lies down it is under the belly and
  shows from the side, or at the rear, below the tail if there is room and over it otherwise, and shows from behind.
- **Anatomy on a lost part** isn't drawn, and the server notes it (`GenitalsComponent.Lost`), so examining doesn't
  describe it. Coverage by clothing goes by region as on any body, even on a part the garment doesn't reach. Underwear
  among the species markings isn't drawn on a custom body, so it covers nothing there and can't be stripped; custom
  markings on the underwear layers do both.
- **Wounds** are drawn by the module from two shipped tiling textures (`wounds.rsi`, `wounds.py`), baked per part
  into the body RSI and shown at three alpha tiers from the part entity's brute and burn damage
  (`BodyRigWoundsComponent`, 10/35/70). The brute texture is grey and drawn in the wearer's blood, which the server
  sends with the tiers (`BodyRigWoundsComponent.Blood`, the colour Wolfmed tints its wounds with). Burns keep their own
  colours. Bandages and treatments don't show on a custom body yet.
- **Gameplay** follows the body at profile load: arms, hands, legs and feet are added from the species' or the
  human prototypes or removed without injury events, `RequiredLegs` is the leg count, and a lost part clears its
  bit so the variant without it is drawn. Gloves are refused when nothing holds items and shoes when nothing carries the body, as the check Shitmed
  has for it never matches a humanoid's slots; a hoof takes shoes and a grasping tail gloves; what is put on by force (a modsuit, spawn gear) still goes on. Hats
  without a head and armbands without an arm are refused too (`BodyRigShapeSystem`), and those put on by force go in the
  bag; no other warped slot is closed. A part joins the body only in a slot whose name contains its own ("left arm"), and a
  hand is named after its slot, so further limbs of a side go in numbered slots ("left arm 1", "left hand 1").
- **Pixels are read by each side.** The sandbox lets shared code write an image's pixels but not read them, so
  `BodyRigCodec` takes a reader: the client's goes through its pixel span, the server's by index.
- **Sprites are read through RSI loading.** A packaged client has RSIs packed and no PNGs to open, so the human
  reference, the templates and the wound textures are read while their RSI loads (`BodyRigSystem.Rsi.cs`).
- **Saving over an entry is free.** Its row is marked `Revision`, which the daily limit doesn't count. Each save
  deletes what the player saved over before but for the last ten bodies, unless a library, a profile or somebody in
  the round has it.
- **Removing goes by hash.** `Unlisted` is on the stored body, not on one library's entry, so it holds for every copy a
  player kept, and neither the cleanup nor a save deletes such a body, which would forget it. The admin library lists
  by when a thing was last saved or shared, whichever is later, so one swapped for another after sharing shows up.
- **The builder is gone.** The character studio (`Docs/_WG/CharacterStudio/DESIGN.md`) took its place, and replaced
  a part's role with a kind and abilities.
- **Frames are the player's.** An animation belongs to a trigger (`BodyRigTrigger`: Walk, or Pose, of which there may be several) and is a list of
  frames that say how a part moves, relative to what it is attached to, and the art it is drawn with instead.
  `BodyRigPose.Apply` makes a plain body of one, which is baked like any other, clothing maps included: refitting to
  each frame keeps a uniform on a moving leg, while the standing maps would let it slip. A frame's composites and
  maps replace the standing ones by `LayerSetRsi`, so no layer is remade. A frame that isn't made yet keeps the one before it
  on screen. `BodyRigSystem.Ahead` lists those a body may show soon, the next first. A body without animations keeps its version 4 bytes, and so its hash;
  one with only a walk keeps version 5.
- **Walking is read on each client** from the mob's held movement keys, so nothing is sent for it. Without a stride, frames last
  longer at a walk than at a run.
- **A stride ties a walk to the ground** (`BodyRigAnimation.Stride`, pixels in one round). Its frames go by how far the mob
  moved in what it stands on, as it is drawn, so feet stay put at any speed, on a moving ship and against a wall. A change of
  grid or a jump no body could make is no step. Against the way the mob faces the frames go backwards. Frame times are then shares of the stride.
- **A walk and a run** (`BodyRigGait`) may both be made for the standing body and for each kept pose. The run plays from 3.4 tiles
  a second on and the walk below 3.0, by the speed over the ground, smoothed over a quarter of a second. The round goes on from the
  one in the other. Either stands in for the other where only one is made.
- **Talking is read on each client** from the local and whispered lines it hears of the mob (`BodyRigSystem.Talk.cs`),
  for as long as a line takes to say, so nothing is sent for it either. A body has at most one talk
  (`BodyRigTrigger.Talk`), played over and over like the walk; a pose or the walk goes before it. It is stored as the
  walk is, so no version was needed.
- **Poses are actions.** `BodyRigPoseSystem` gives the wearer an action for each pose, with its number as the icon and its
  name as the tooltip, when its limbs are fitted. Falling and getting up end a pose that isn't kept at once, and losing
  consciousness ends any. The actions are prototypes (`poses.yml`), one for each pose and each loop
  of `BodyRigCaps.Raised`.
- **Poses are a tree** (`BodyRigAnimation.From`, the pose one is struck from; -1 is the standing body). A pose's frames are the way
  in from there, and backwards, half as fast again, the way out. `BodyRigFlow` works out the way from any point among the poses
  to any other: up to the last pose both have in common, and down. A pose that ends does so in its `From`, and is hurried to
  its end by anything else. `BodyRigPosesComponent` sends the goal, the point the body was at when it was set, and when that was.
  Nothing more is sent on the way, and the server works out the point only when something changes. The button of the pose held
  leads back to its `From`.
- **A client goes the way from the frame it shows** (`BodyRigSystem.Flow.cs`), and not from the point the server names, which is
  only for a body it hasn't seen before. So a late word, a clock that differs, a wrong prediction or a frame that isn't made yet
  never makes a body jump: the way only starts later. A way waits a second at most for a frame, and not at all while the body moves.
- **Moving leads to the nearest kept pose** on the way to the standing body, in a quarter of a second at most (`HurryTime`), and the
  walk begins there. A button for a pose that isn't kept does no more than that while the body moves. Loops for standing or
  moving rest on the way.
- **A kept pose can have a walk** (`BodyRigAnimation.Pose`, the pose's place among the poses; -1 is the standing body's
  walk). Its frames are relative to the standing body, like all others. It is stored in version 13, written only for a body with
  such a walk. Taking a pose out takes its walk along and renumbers the others (`BodyRigData.RemoveAnimations`); what was struck
  from it is struck from where it was.
- **Poses struck from others, strides and runs are stored in version 14**, written only for a body with any. A build that doesn't know
  it refuses such a body whole. All others keep their version, bytes and hash.
- **More animation for listed accounts** (`BodyRigCaps`). `Limits.Caps` is what a check goes by, and what is read of a
  stored body is always checked against the raised caps, so everybody sees one. The server marks a body over the ordinary
  caps as it reads it (`BodyRigData.Raised`), and `Apply` puts one only on a humanoid that was made for a listed player
  (`BodyRigRaisedComponent`, set as it spawns): a profile alone could name anybody's body. The caps on loops are lower
  than frames alone would allow, because all their sheets are drawn out in the frame a body comes into sight.
- **Frames are made on another thread, and ahead** (`BodyRigSystem.Frames.cs`). `BodyRigBaker.Bake` changes nothing of
  what it is given, and `BodyRigArt` packs what it drew into the one file the engine loads an RSI from, uncompressed. So a
  worker does both, one frame after another, and the main thread only loads what is done, for about 3 ms each time the
  screen is drawn. The next frames are picked anew each time: what the player's own body or a doll shows, what others show,
  the rest of the player's own body, then the others' walks. Among others the animation with the fewest frames left goes
  first, so that of forty people one after another walks rather than all of them late. A frame nobody wants any more isn't
  begun, and one that is done for a body that was let go of is thrown away. Bodies of the studio are made at once, as their
  player draws on them. `wg.body_rig.frames_ahead` turns the worker off, which most tests need, as they count ticks.
- **A frame has only what it needs.** A picture that is there several times, such as an empty facing, is in the file once;
  the loader then points each state at its picture (`LoadRsi`). States that look as they do on the standing body are that
  body's own (`BodyRigArt.Prints`). What a looping part shows at rest is left out where the loop's own layers draw it. The
  maps of a slot are made once something is worn there, and that of the flames once the body burns; until then what is put on
  isn't seen on that frame. A slot whose garments are drawn out as pictures keeps where the cloth is from in one number for
  each pixel (`BodyRigFabric.Fold`) instead of a map. That comes to about 0.5 MiB for 24 parts in four garments.
- **Frames have 128 MiB, and those of one body 64.** What a body shows, the pose that belongs to it and its walk stay.
  To make room for a frame that is shown, what nobody wanted for longest goes, then what was made ahead for others, then
  what was for the player's own body. One made ahead never pushes out another, so nothing is made over and over. A body
  whose frames find no room stands.
- **A client sends a body packed** (`BodyRigForm.Packed`): sheets as runs of pixels, a few hundred kilobytes where the raw
  ones took ten megabytes or, for a raised body, thirty. Its length is checked against the account's caps before it is read, and its
  frames and redrawn parts as they are. How many poses and loops it has, and its size as it is stored, are checked once it is read. No
  picture of a client's is ever decoded.
- **A frame can show what the standing body hides** (`BodyRigAnchor.Shows`). Of the anchors that say whether an item is
  seen in a facing, the last decides: the body's, the frame's, then those of the loops on the part. One that must be seen
  is still never hidden from every side. Stored in version 13.
- **Items are fitted by what shows of them** (`BodyRigFit`, `BodyRigSystem.Fit.cs`). An anchor's box is solved from the bounds
  of the item's visible pixels, all its layers together, in the side of its art that is seen: its size first (50 to 200
  percent, one way at most half as much again as the other, never under 100 for a slot that can hold a weapon), then the edge
  it is held to, then whole pixels. X and Y come on top, so a frame still moves it from there. The bounds are found once.
- **An item under a part is masked, not moved.** Layers can't change places by facing, and splitting the composites at every
  part an item may go under would take more of them in every frame. So the item stays on its layer, and what the parts over
  it cover (`BodyRigFit.Cover`, in the frame and the loop steps shown) is cut out of it by a mask in its own pixels, which a
  layer beside it hands to its shader (`mask.swsl`) as clothing's maps are. A mask is as large as the item's art, 4 KB for one of 32 by 32, and made when it is first seen;
  512 are kept for a body. Loops of different lengths make for thousands of them, so only the steps of loops with something over the item
  tell masks apart, and four covers or masks are made each time the screen is drawn, those of weapons first, but for one that is kept for bodies that wait for none, and of each the body that waits longest;
  until its turn a layer keeps the mask it had for the same art from the same side, or shows whole. Masks that nothing shows any more are drawn over by new ones. They aren't disposed of: the engine
  throws when something still draws a texture that was. Frames and steps that hide the same pixels share one, so a wag that goes nowhere near an item
  costs it nothing. What is always over items is better drawn in front of clothing, which takes no mask. What is worn between the item and the body shows through. An item with a shader of its own, or one
  that can be a weapon and would show less than a third of itself (`MinSeen`), is drawn over the body as before.
- **Kinds of items** come from what an item already is: its components, its `Scarf` tag and the folder its worn art is in. An
  anchor for a kind takes the place of the slot's own for those items, in the body and in a frame. A cloak is any neckwear
  that covers at least 70% of a human's back and 12% of the legs from behind (`BodyRigDrape.Hangs`), whatever its folder. In a hand, a weapon of
  size Large or more is a `LongWeapon`, and any weapon held in both hands (`WieldableComponent.Wielded`) a `WieldedWeapon`.
  The art of a weapon may change before it counts as held in both hands, or not at all, so the client looks whether that
  changed and then draws what is held anew.
- **Cloaks split at a tail** (`BodyRigDrape`, `BodyRigSystem.Drape.cs`). A cloak through a suit's map becomes trousers, so it is
  painted instead: laid in its box row by row, no wider than the body and hanging straight down from where that is widest
  (`BodyRigStretch.Drape`), or left where it is (`Split`). The tail's root is the end of the tail that lies on the body,
  farthest along it from the tip; within 2 pixels of the middle, or for a tail that is even on both sides, it is in the
  middle, and a player can set it (`RootX`, `RootY`). From there down the cloth opens by a quarter pixel on each side a row,
  the hem rises by up to 2 pixels beside the slit and the garment's own lowest row runs along both edges. A cloak that ends
  less than 7 rows under the root is made up to a quarter longer. The picture is one sheet for each layer, facing and frame
  it is seen in, kept with the frame's other cloth; the slit stays put while a loop wags the tail. A cloak that is turned
  goes by its box as other items do. Nothing is split unless the body says so in that facing.
- **Weapons are held whole** (`BodyRigGrip`, `BodyRigSystem.Grip.cs`). In-hand art is drawn around a human's hands, and most
  weapons fall into pieces without them. On every custom body, a gap of up to 6 pixels of which half lies on a human's hand is
  closed from the pixels at both of its ends, no thicker than the thinner one; what faces each other along the weapon's
  length is filled between. A weapon that is still in pieces from the east or west, as the far side of a rifle is, is shown from the
  other side instead, mirrored (`BodyRigGrip.Whole`); from behind it stays in the pieces that a body hides the middle of. Last, a
  gap of up to 8 pixels between two halves that an arm covered is closed, though a sling or a magazine joins them. Of the 3228
  views in the repository that aren't from behind, that leaves 70 in pieces, nearly all of things that are. Otherwise no pixel of the art is changed, but for faint ones in a gap. Only guns and melee weapons are done, as a bar across a folded cloak looks wrong, and no
  layers that glow or have a shader. A picture is made of each state when it is first held, for all wearers. What was added
  is left out by the item's mask where a part that holds things shows, so a paw in the right place is still around the handle.
- **Held by the grip** (`BodyRigHold.Grip`, `BodyRigGrip.Point`). In-hand art has the item in a human's hand, so the middle of
  what of it lies under that hand, gaps closed, is where it is gripped, and that goes to the middle of the box. For a weapon in
  both hands it is halfway between them: by the rear hand alone, an axe or a spear sticks out far to one side of a mouth. A
  hand behind the body counts where it is. If the art has only one hand on it, it goes to the place of that hand instead, as it
  would held in one (`BodyRigGrip.OnlyHand`), if the place for both has a box there. Whether it is seen stays with the place for both hands. An item with nothing there is held by its
  middle. What has storage hangs from its handle instead (`BodyRigGrip.Handle`): the top of it, in the middle of its width, as a
  human's hand is drawn over the box.
- **What decides whether a weapon is seen** is in one place (`BodyRigSeat`, `BodyRigPlace.Of`), for the game and the Studio: which anchor an
  item goes by, the side without art, and the facings it is hidden in. An anchor that only weapons go by hides them only where
  the slot's anchor for all items hides too, so that nobody can hide a gun and show a toolbox.
- **In a mouth** (`BodyRigHold.Mouth`) an item is held by its grip across, but in height by its top: the highest pixel within 3
  of the grip, once it is turned, goes to the top of the box. Held by the middle, a thick gun covers the nose and the eyes and
  a thin shaft hangs under the chin. What only one column of pixels reaches doesn't count, as a mouth is around what is beside it:
  by the tip of its crossguard, a sword hangs at the chest.
- **Level** (`BodyRigLevel`, `BodyRigGrip.LongAxis`) turns an item by the angle its long side is drawn at, about its grip, before
  the anchor's own turn. Rifles are drawn some 40 degrees one way and swords the other. Less than 10 degrees is left alone.
  So is what has storage, and what isn't clearly long: its pixels have to spread 1.5 times as far along it as across, which
  leaves shields and brass knuckles as drawn and turns pistols. Bounds don't tell them apart, as an axe's head is wide. The
  angle itself is another matter: grips, magazines and stocks pull the spread off the barrel, by 17 degrees for a pistol. So
  of that angle, level and the diagonals near it, the one with the smallest box around the item is taken. Art in one hand is
  drawn on a diagonal and in both hands level, so the other needs a box a tenth smaller.
- **Turned by half a quarter** (`BodyRigSlant`, `BodyRigSystem.Slant.cs`), as art on a diagonal is to lie level, an item shows a
  picture that is turned already, and its layer only turns by the quarters left. A layer turned by 45 degrees has every pixel as a
  square on its corner, and a line one pixel wide that runs diagonally, such as a crossguard, becomes a row of them. In the picture each
  pixel is the one its middle falls on, and what only touches at corners is joined to a solid line. It is made once for a piece
  of art, when it is first needed. Items at any other angle, and those that aren't turned, are drawn as they are. Points, grip and
  the like are always measured on the item's own art. The studio's canvas turns its samples as layers are.
- **The far hand.** Art for the hand on the far side is cut out around a human's legs. An anchor can show the near side instead
  (`View`), flipped, held by the grip and under the trunk; the body then hides what it would.
- **Short weapons** (`BodyRigItemKind.ShortWeapon`) are the guns and melee weapons in one hand or suit storage under the size of a
  long one: knives, pistols, crowbars, bats. A knife can go to another place than a toolbox so. On a body with no place for them
  they go with all in the slot, as before.
- **Small tanks** (`BodyRigItemKind.SmallTank`) in suit storage are told from large ones by their item size, as they are drawn at the
  belt and large ones on the back. Without a place of their own they go where all in the slot does.
- **What is glassy hides little.** A cover holds how much of an item is hidden at each pixel, by the alpha of the parts over it, and the
  mask lets the rest through. What is seen of a weapon through it counts for as much toward the third that has to show.
- **A side an item has no art for** is shown as the facing's own, for that item alone, all its layers taken together. The
  anchor's flip was for the other side, so it is left out too.
- **What can't be drawn stops there.** Bodies are made by players, so what goes wrong as one is put on, placed or drawn out is
  logged once for it (`BodyRigSystem.Make.cs`), kept as nothing to show, and thrown at nobody: not at the game states that
  dress it, nor at the loop that shows the others.
- **Nothing of a body is drawn outside its canvas** (`BodyRigSystem.Edge.cs`). Its pictures can't be, but a looping part's layer that a
  frame only carries along could, and the wounds, markings and visor on it. Where a frame puts anything of it over the edge, that step
  is shown as drawn anew in the frame, which is cut there: one picture for each step and frame, two each time the screen is drawn, at
  most 128 for a body. Until it is there the part shows at rest, from the frame's own picture. A step that is off the canvas
  altogether takes no picture, so a body can keep parts out there for the frames that show them. Worn and held items keep rules of their own.
- **Wounds stay on their part.** They are cut to what shows of a part, so where a frame or a loop's step draws the part anew
  they are cut again to that (`BodyRigBaker.Owners`), the first time a hurt part is seen in it, a few each time the screen is drawn. Without a place on it they
  don't show. Burns are the same layers; dressings and rot aren't drawn on custom bodies, and blood stains are a shader over the
  whole sprite.
- **A frame can say there is no box** (`BodyRigBox.NoBox`), as `BodyRigOrder.Top` undoes an order. It means nothing on a
  standing body, and isn't stored there.
- **Cloth in shadow** (`BodyRigClothSides.Dark`) is painted at 55 percent of its light, for a limb seen between others, such as the far
  forelegs from behind. It costs what cloth from another side does, and does nothing on wrapped parts, which are shaded as they are.
- **Cloth from another side.** A displacement map only moves pixels within one picture, and the pictures of a garment's sides
  lie apart in its atlas as its RSI happens to have them. So where a part takes its cloth from another side
  (`BodyRigPart.Cloth`, for each garment slot and facing), the garment is painted on the body's canvas (`BodyRigFabric.Paint`) once for each frame it is
  seen in, and its layer shows that picture with a map that moves nothing: one sheet for each garment and frame, as a wrapped
  part takes, and no layer more. Quarter turns of the facing's own side need no picture. A frame can say otherwise for a part
  (`BodyRigFramePart.Cloth`): the facing's own side is named there as any other is, as 0 is for what the standing body has.
- **A frame can turn what a part carries** (`BodyRigFramePart.Turn` about `PivotX`, `PivotY`). Items, hair and anatomy on the
  part and on all attached to it go around that point and are turned by as much, after their anchor and its box have placed
  them (`BodyRigCarry`). First the part's own turn and move, then those of what it is attached to; a loop's before the frame's.
  The art of parts isn't turned: a pose draws that anew. What must be seen can't be turned off the canvas.
- **Loops are animations of one part** (`BodyRigTrigger.Loop`) and all that hangs from it: they may change nothing else.
  No code knows what a tail is. The composite of a depth stops at the first looping part in its order, and what draws
  from there on are runs of parts on layers of their own (`BodyRigSlice`), every other one a looping part, so order and
  depth hold. A run's steps are states of the standing body's RSI, made once. No picture of the rest of the body is
  made for a loop, so loops, the walk and poses run side by side without multiplying.
- **A part plays one loop with a button at a time.** Starting another puts out the action of the one before it.
- **A body taken off by an admin** leaves its limbs. Abilities, names, sockets and mounts go with it, and only its own
  legs carry the wearer. One whose body had none needs none: it gets up and goes at its own speed.
- **A body replaced by none** (a DNA scrambler, or any other profile that names no body) gives its wearer the species'
  limbs back: the species' body prototype is fitted like a custom body, without the limbs the wearer had lost. What has
  no species body to go back to is left as when an admin takes the body off.
- **A limb that comes off** shows its own art, with that of what is drawn on it and isn't a limb
  (`BodyRigSeveredComponent`, which gives the body's hash and the parts). The limbs on it come off too, each by itself.
  It is made on each client from the body's data, so nothing more is sent.
- **Bonuses count as a human's.** What each hand multiplies do-afters by is raised to 2 / hands, so four fast hands are
  as fast as two. A body made with one leg gains half of what a better leg gives. A mech takes every hand.
- **Low power** goes by what holds things. The choice is of arms, and of every other holder that has no arm above it:
  a tail, or a hand on the torso. What the powered one hangs from has power too.
- **A stump** has the slot it was left in, so putting one of several like limbs back closes its own.
- **Added limbs are the species' own** (`NaturalLimbs`, from the body prototype), not copies of the ones worn, so a
  cybernetic arm is never given again. Augments go in after the fit, in the limb they were picked
  for: `ReplaceLimb` puts the new one in the same slot, moves what hangs from the old one and keeps its part, so nothing
  reads as lost. Limbs are numbered by `BodyRigRules.Limbs`, in part order within a type and side.
- **Chassis get chassis limbs.** What a body needs and the species has none of is made like the torso: `SyntheticLimbs`
  for a mechanical one, `HumanLimbs` for flesh.
- **Checking, encoding and decoding a body** is done off the main thread. The wait between two saves starts when one is
  asked for, whether it is accepted or not. A body that is saved or blocked while it is being read is read again. A client reads and
  checks what the server sends it off its main thread too, and lets go of what is blocked meanwhile. Baking stays on it.
- **Refitted clothing is drawn as for a human**, whatever the wearer's species has drawn for it: the maps are made from
  the human's. It is the species' art only where there is no other. Hats and the like aren't refitted, and stay as the
  species has them, except eyewear on a body with an eyes anchor: the anchor is measured from where a human wears it.
- **Stored bodies are read against `Limits.Widest`**, the most any settings allow: what a save accepted stays wearable
  when the settings change. Settings are checked when a body is saved.
- **Which loop shows** is read on each client. Of one part's loops, that started with its button goes first, then one
  for standing or moving, then one that always plays. A frame of the walk or a pose that changes the part itself shows
  it as drawn there; one that only carries it along shifts its layers. Only the living loop. A loop with a button is
  an action after those of the poses and neither moving nor falling ends it; consciousness lost does.
- **Loops can wait, or play with another.** A loop that starts over has a shortest and a longest wait (`ShortestWait`,
  `LongestWait`, milliseconds). Each client picks a time between them after each play, and one up to the longest before the
  first unless it has a button, so two clients don't see the same moment. A loop that follows another (`Follows`, its place among the loops) has no
  time of its own: it goes by when the other's last play began. That time runs while either of them plays, so the one that is
  followed may rest or be for another pose. One with a button can't be followed, as it only plays on request. While a loop rests,
  the next one on its part shows. In the studio a loop played by itself doesn't wait; the dolls at rest play them all as in the game.
- **A looping part wears nothing in its depth.** Clothing is one warp of the whole body per frame, so a part that wears
  it would need a map for every step of every loop with every frame. A part drawn behind or in front, or that wears
  nothing (`BodyRigWear.None` or `Under`), may loop. Clothing is cut only around what such a part covers in every step
  (`BodyRigLoops.Steady`), so it doesn't flicker.
- **Loops can't hide a body**: what stays in every step must show the pixels a body must, in the walk and poses too.
- **Markings over a looping part** are cut apart (`CustomMarkingSystem.PiecesOf`): its piece moves with it. Where a
  step draws the part again the piece stays as it is and can't follow the new shape. A marking on the hair is one piece.
- **Stored in version 7**, written only for a body that has loops, so no other body's hash changes. Waits and what a loop
  follows are stored in version 13, likewise only for a body with any.
- **At most 128 MB of baked frames** are kept over all bodies beyond those shown.
- **What a frame moves besides the parts**: hair, hats, masks, held items and mounted gear go with the part that carries
  them (`BodyRigPose.Carrier`), and markings pixel by pixel with the part under them. Wounds shift with their part.
- **Gaps in frames.** Things in slots without an anchor, cuffs and sprites too large for a warped slot stay where they
  are. A part keeps its depth and order.
- **Off the canvas.** A marking in a frame that moves all of it off the canvas isn't drawn until it is back.
- **Asking a body what it has.** Other systems ask by what parts do, not by what they are, so the answer holds for a
  body that holds with a tail or goes on one (`SharedBodySystem.BodyRig`): `WgHolders` (what holds items), `WgCarriers`
  and `WgCarriedWhole` (what carries it, and whether that is all it needs), `WgLimbs` (what hangs from the torso or a
  segment, but the head), `WgHolds` and `WgCarries` (of a limb and what hangs from it), `WgLostLimbs`, and `WgPartOf`
  (the part a hand is). They answer the same as a count of arms and legs for a body that has two of each. A zone of
  the targeting doll is asked of `WoundTargetResolver` (`GetLimbs`, `Aimed`), not by a type and a side.
- **Overlays.** What another system draws on a humanoid for the human frame is given to `FollowBody` once its layer is
  made: with a slot it is placed at that slot's anchor as clothing there is, and with none it isn't drawn on a custom
  body. It is as its owner drew it once the body is off. The suit storage tank goes by the suit storage anchor, the
  shoulder cannon by the back's, and the MOD ash coat isn't drawn. Cuffs and bolas stay where they are, as do
  overlays on the chest (an anomaly host's glow, a burst), which are at the human frame the body is drawn around.
- **Known gaps.** Clothing a species alone has art for isn't refitted.

## The model

A **body** is immutable and stored under a hash of its contents, like custom marking art.

- **Canvas**: 32 or 64 pixels square (`wg.body_rig.max_canvas`). Four facings, laid out as an RSI state.
- **Frame**: where the 32x32 human frame sits in the canvas. The frame's centre is the entity's position, so a
  human-shaped body in a 64 canvas stands exactly where a human stands. It is also where 32x32 things that are not
  refitted (custom markings, effects) draw.
- **Parts**, up to `wg.body_rig.max_parts` (24). Each has:
  - **Name**, given by the player.
  - **Art**: one sheet of four canvas-sized facings, stored under its own hash so a part used twice is stored once.
    The silhouette is the art's alpha, wherever another part hides it or not. This matters: the generator has to
    tell a part hidden behind another from a part of a different shape, so a body is never one flattened picture.
  - **Role**: what it is in play. `None` (decoration), `Torso`, `Head`, `Arm`, `Hand`, `Leg`, `Foot`, `Tail` or `Segment`, with
    a side (left, right, middle) for hands. Exactly one torso; at most one head.
  - **Parent**: the part it is attached to. Losing a part hides everything attached to it.
  - **Wears**: one of the ten human parts (torso, head, each arm, hand, leg and foot) or nothing. It decides which
    clothing the part shows, not what the part is: a paw may wear a foot's clothing. Picked for each warped slot by
    itself, so a limb can wear a trouser leg and no shoe; it starts as what the part's kind and side wear on a human.
  - **Depth and order per facing**: behind the body, in the body, or in front of clothing; and where in its group
    it draws. Per facing because a tail is behind the body from the front and over it from the back.
  - **Mount**: the gear mount it has (`GearMounts`), or none. Any kind may have one, decoration too; it is there while
    the part and all it is attached to are.
  - **Visor**: whether the part is the screen of a visor. Only decoration can be, and one part of a body. A species with a
    visor (`RaceProtogen`) has its face drawn inside the part's art, and any other shows the art.
- **Anchors**: for each rigid slot (`head`, `eyes`, `mask`, `ears`, `neck`, `back`, `belt`, `id`, `suitstorage`) and
  for hair, an offset and an angle per facing from where a human wears it, or hidden in that facing. Each hand part has
  one for the held item, and each part with a gear mount one for the gear. Items can be flipped too. Breasts, penis (with
  the testicles) and vagina each may have one, with the part they are on. A frame may have anchors of its own, which
  come on top of the standing body's and of the move of the part that carries the item.

Several parts may wear the same human part of a slot. Where the slot dresses that human part they **share** it: each
wears the whole of it and what hangs loose close by. Elsewhere the first in the list is the **primary** and wears
everything near it, and the others are **extras** and wear only what lies on them. A part may also be **wrapped** in
the cloth of the legs, in the uniform and the suit.

Warped slots are `jumpsuit`, `outerClothing`, `gloves` and `shoes`. All others are rigid.

## Drawing a body

Layers can't reorder by facing, and a body may have 24 parts, so parts are not drawn as layers. The client **bakes**
a body into a few sprites, once per body and set of parts still attached, and caches the result:

- Three composites: `behind`, `body` and `front`. Each facing is the parts of that depth drawn in that facing's
  order.
- A `mask-<part>` state per part with a role: the pixels of it that show. Wounds are clipped to it.
- One displacement map per warped slot.

They are put into a `MemoryContentRoot` as packed RSIs (`BodyRigArt`) for as long as loading them takes, under a path keyed by
the body's hash and the bitmask of parts present. Losing a part is rare, so there are few variants.

On the sprite: the species' base part layers and its markings are hidden, as they are drawn for a body that isn't
there (the studio makes a part of one instead); `behind` goes under everything, `body`
where the base parts were (under the jumpsuit layer), `front` over the clothing layers. All three and every warped
clothing layer are offset so the frame's centre is the entity's position. Hair and facial hair draw at the hair
anchor. Custom markings sit around the composites by placement and lose the pixels on a lost part
(`CustomMarkingSystem.BodyRig.cs`); 64 art draws on the whole canvas of a 64 body, 32 art in the frame.

Clothing, in `ClientClothingSystem` next to the LegStyle hook (a body takes precedence over leg style, sex-specific
maps and species clothing states; a body always wears the plain state):

- **Warped slot**: the baked map replaces the slot's `DisplacementData`. On a 64 canvas the garment layer is also
  scaled by 2 (if finding 2 holds).
- **Rigid slot**: no map; the layer is moved by the slot's anchor, or hidden.
- A garment whose RSI is not 32x32 is treated as rigid.
- NeckSuits draws a suit worn in the neck slot as outer clothing; decide warped or rigid from the slot it draws as.

In-hand sprites are moved by the anchor of the hand's own part. Each hand has its own layers, with keys of its own
while another hand draws with the same side's art. A hand in the middle draws items with their right-hand art, as
items have none for the middle and the studio's sample is drawn the same way.

## Making a map

This began as `build_map` in `Tools/_WG/BodyRig/rig.py`. `BodyRigBaker` has since gone further: sharing, borrowing,
hanging and wrapping ("As built") are not in `rig.py`. For one facing and one warped slot:

**Human reference** (the same for every body, so compute once). The ten base layers of
`Mobs/Species/Human/parts.rsi` in draw order: `torso_m`, `head_m`, `r_arm`, `l_arm`, `r_leg`, `l_leg`, `l_foot`,
`r_foot`, `l_hand`, `r_hand`. For each: its full silhouette, the pixels of it that show, and for every pixel of the
frame the distance to its nearest shown pixel and where that is. `cell` is the part nearest to each frame pixel,
the earlier part winning a tie.

**The human parts a slot dresses:**

| Slot | Parts |
|---|---|
| `jumpsuit` | torso, arms, legs |
| `outerClothing` | all ten |
| `gloves` | hands, arms |
| `shoes` | feet, legs |

**Steps:**

1. Take the body's parts that are present and at `body` depth in this facing, in draw order. `shown` is the top
   part at each canvas pixel.
   A segment's pixels that lie over the limb it is on are that limb's, in a slot that dresses the limb.
   In a map of a body that wraps, steps 2 to 5 also give the second map, without the legs on the wrapped parts.
2. **Claim.** Every canvas pixel goes to the part whose shown pixels are nearest (Euclidean; the earlier part keeps a
   tie), within the part's reach: a part that wears nothing reaches 0, so it keeps only its own pixels and clothing
   is cut away there, and so does a wrapped one; of several wearing the same human part each reaches 3 in a slot that
   dresses it, and in others all but the first 0; a primary reaches everywhere.
3. **Fit.** For each part that wears something, reshape the human part's full silhouette (placed at the frame) into
   the part's full silhouette: rows are spread over rows, ends meeting ends, and each row's span over the matching
   row's span. A pixel outside the silhouette keeps its distance from the edge, so loose cloth follows the part.
   This gives, for every canvas pixel, the garment pixel it would wear (`fit` and `_spread` in `rig.py`; rounding
   is `floor(x + 0.5)`).
4. **Check.** A claimed pixel is drawn only if its garment pixel is inside the frame and belongs to the same human
   part (`cell`), so a sleeve never picks up chest cloth. For an extra it must also lie within 1 pixel of that human
   part's shown pixels. For any other whose garment pixel lies on the human part but is hidden behind another one
   (a sleeve over the chest in a side view), take that part's nearest shown pixel instead, if it is within 4.
   A part that is not an extra and finds cloth of its own for less than three quarters of its shown pixels wears the
   other side's if that gives more. A wrapped one gets tones instead, which become pixels of a garment once one is
   worn ("As built").
5. **Write.** Red is `128 + sx - gx` and green `128 + sy - gy`, alpha 255, where `(sx, sy)` is the garment pixel and
   `(gx, gy)` the garment texel this map pixel covers before displacement: the map pixel itself at scale 1,
   `floor((p + 0.5) / 2)` at scale 2. Everything else stays transparent.

Parts at `behind` or `front` depth take no part in a map: they neither wear nor crop.

The reach of 1 and the in-paint reach of 4 are `EXTRA_REACH` and `INPAINT_REACH`. If step 0 shows the vertical
direction is the other way, only the green channel's sign changes.

## Gameplay

The character keeps its species' body prototype, organs and Biotype. After that body is built (after
`WGBiotypeSystem.Apply`, at the same two call sites), the limbs are made to match the body's parts:

- **Torso and head** always exist in play, even when the body draws no head: the brain has to be somewhere. With no
  head part, head wounds show on the torso part.
- **Arms and hands, legs and feet, tails**: surplus limbs are removed quietly (as `WgRebuildBody` does it, with no
  injury events), missing ones are spawned from the species' own limb prototypes and attached under new slot ids.
  A species with no such limb takes the human one, and a chassis the IPC's.
- **Hands** follow from the hand parts through `HandsSystem.TryAddHand`. Grep for the hard-coded `"left hand"` and
  `"right hand"` hand names and make each of them cope with a body that lacks that hand.
- **Legs**: `RequiredLegs` is set to the body's leg count, so a four-legged body loses a quarter of its speed per
  lost leg and a legless body moves more slowly and never falls for lack of legs.
- **Slots**: a warped slot that no present part wears is closed. There is no slot-disabling API, so cancel the
  equip attempt and show the slot as blocked; a loadout item for a closed slot goes to the bag or the floor. A body
  with no feet therefore has no magboots, which is a real cost and needs no extra rule.
- **Collision**: what moves stays as it is or is smaller, as doors are one tile wide. What is hit follows the art.
- **Budget**: parts beyond a human's cost points and parts fewer than a human's give some back, from a prototype
  the designers tune (`wgBodyRigCost`: extra hand, extra leg, the 64 canvas, missing hand, missing leg). The numbers
  are the project owner's to set; it ships with every cost at zero (`costs.yml`) and no budget (`wg.body_rig.budget`,
  0). `BodyRigRules.Cost` is checked when a body is saved, so a budget set later takes no saved body away.

Each part with a role is tied to one body part entity; a networked component on the mob holds that table and the
bitmask of parts present. Until step 4 the table ties roles to the species' ordinary limbs in order, and parts that
find no limb are always present.

## Wounds

Wolfmed draws wounds on `HumanoidVisualLayers` layers with per-species offsets
(`Content.Client/_WG/Wolfmed/Damage/DamageVisualsSystem.Wolfmed.cs`); on a custom body those layers are hidden. The
module draws its own instead: for each part with a role, a layer of a shipped tiling wound texture per damage group
and severity (`Resources/Textures/_WG/BodyRig/wounds.rsi`, 64x64), cut to the part's `mask-<part>` state by a mask
shader. `CustomMarkingSystem.Erase.cs` and `LegStyleSystem.Outline` both feed a mask layer to a shader this way.
Bandages and treatments follow the same path. Blood colour comes from the BloodColour module.

Check how `PartDamageVisualsComponent` projects damage: it is keyed by humanoid layer, and a third arm has none. It
needs a projection per body part entity.

A lost part clears its bit, and the client bakes or loads that variant. The severed limb's item shows the part's
own art.

## Storage, network and limits

Modelled on CustomMarkings; share code only where it is already general.

- Tables for part art (hash, canvas, pixels), bodies (hash, the structure above) and a per-player library (name,
  body hash, character slot or all characters). The profile stores the body's hash. Migrations are named
  `WolfgateBodyRig`.
- Clients upload raw pixels and plain numbers; the server validates, hashes and encodes. Art travels on request by
  hash, a part at a time. The server keeps no decoded art: it reads each limb's area once and drops the pixels.
- `HumanoidCharacterProfile.BodyRig` and `HumanoidAppearanceComponent.BodyRig` (partials in the module), applied in
  `LoadProfile`, so cloning and polymorphs carry it.
- Validation, in shared code: canvas and frame in range; part count; one torso; parents form a tree; hands and legs
  within the caps; every facing shows at least `wg.body_rig.min_pixels` (60) at least half opaque pixels inside the frame, so no
  body is invisible or a speck. With the fairness rules on, half of that must stay when every limb but the head is off.
- Admin: saves are logged under the Identity log type with the hash; a verb and a command block a body or a part's
  art by hash; `wg.body_rig.enabled`, a daily upload limit and an unused-art lifetime, as CustomMarkings has.

## The builder

A Custom body card in the creator's Body tab opens a window with:

- The part list: add, duplicate, mirror to the other side, delete, reorder.
- For the part picked: import its art from a PNG (four facings, canvas size) or export it; role, side, parent,
  wears; depth and order per facing.
- The frame's position and the anchors, dragged on the preview.
- A preview from all four sides, naked and in each of a fixed set of real outfits, with every slot toggleable. The
  preview is the real renderer on a doll, not a mock-up.
- Validation errors as the server would give them, and the budget.

Art comes from files at first. Drawing in the game is a later step: reuse the custom marking editor's canvas if it
can take a canvas size.

## Steps

One pull request each. Stop after each for review.

0. **Proof in game.** Throwaway; nothing from it merges. Generate the test bodies and maps with the Python tools,
   ship them as a temporary RSI and a dev entity, and answer the three open questions above, plus where `behind`,
   `body` and `front` must sit among the species layers. Compare screenshots with the tool's `<body>_outfits.png`.
   Write the answers into this file under "What is already known". If question 2 fails, the art may still be 64 but
   clothing only shows inside the frame: maps stay 32x32 and nothing else in this design changes.
1. **Shared core.** The body structure, its validation, and the baker (composites, masks, maps) as pure shared
   code with no engine types. Tests in `Content.Tests/_WG/BodyRig`: a body equal to the human reference gives
   identity maps for every slot; no map samples a garment pixel of another human part; maps match the Python tool's
   for the test bodies. The Python tool finds nearest pixels with SciPy; where two are equally near, the port may
   pick the other, so compare those pixels by distance, not position.
2. **Storage and renderer.** Database, messages, profile field, the client baker cache and layers, the clothing and
   in-hand hooks, admin controls. A dev command loads a body from a folder on the server and puts it on a mob, so
   this step needs no UI. Gameplay is still the species' own.
3. **The builder.**
4. **Gameplay follows the body.**
5. **Wounds and lost parts.**
6. **Later, each on its own:** drawing in the game (built); a walking animation (built); poses (built); loops (built); glowing pixels; parts tinted by skin colour;
   a pivot for lying down and a seat anchor for chairs, beds and being carried; a few fixed collision sizes; a
   repaint of clothing-less parts in the garment's colours (`drape` in `rig.py`; it needs a palette shader).

Known to look wrong until step 6: a tall body lying down rotates about the sprite's centre; chairs, beds, bodybags
and carrying assume a human; the Wolfmed health doll and the targeting doll show a human. For steps 4 and 5, list
every human-shaped screen and decide for each whether it gets a generic part list.

## Traps

- Client and Shared code runs in the sandbox (`AGENTS.md`, Engine traps). The baker is plain arrays and integer
  maths for that reason.
- The baker runs on every client for every body it sees. Use an exact two-pass distance transform, not a search per
  pixel, and measure a 24-part 64x64 body before step 2 merges.
- Only one system may subscribe a given component and event pair. Rebuild the layers after
  `HumanoidMarkingsAppliedEvent`, as CustomMarkings does, and check who already listens.
- A `MemoryContentRoot` can't be unmounted and the resource cache keeps what it loaded. Cap the cached variants.
- A displacement map must never point outside the garment's own frame: neighbouring frames share the texture.
