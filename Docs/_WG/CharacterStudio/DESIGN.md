# Character studio: design

For the agent implementing this. Read `AGENTS.md` first; everything here follows its rules. The studio window and
its controller are the new module `CharacterStudio`. `BodyRig` keeps custom bodies (model, baker, renderer,
gameplay) and `CustomMarkings` keeps markings (art, storage, drawing); the studio edits both.

This design replaces the builder section and the part roles of `Docs/_WG/BodyRig/DESIGN.md`. That file stays the
reference for baking, displacement maps, wounds and the body-part plumbing.

## Goal

One editor in the character creator where a player makes how their character looks, in the game, with no external
tools:

- Draw markings on the species' own body, as today. Most players will only ever do this.
- Turn that body into a custom body and reshape it: add, remove and redraw parts in any shape, on a 32 or 64 pixel
  canvas, and say what each part does in play.
- Paint markings on a custom body the same way as on a species body.

The player works on the character itself: they draw on the character as it is drawn in game, click a part on it to
pick it, and drag anchors and the frame on it. Number fields and lists remain for precision, not as the main way
in.

A body and a marking are the same kind of thing: four facings of pixel art layered on a character. A part is art
that the body is made of and that gameplay reads. A marking is art painted on top that gameplay ignores. The studio
shows both in one layer tree, edits both with one set of drawing tools, and keeps one library.

Not goals:

- Engine changes.
- Replacing species. Voice, languages, diet, damage modifiers and Biotype stay with the species.
- Merging the storage of the two modules. Bodies stay one blob each, markings stay art by hash; the studio joins
  them on screen, not in the database.
- An in-world machine or place where bodies are made. "Working on the character" is the diegetic part.

## Decided

By the project owner, 2026-11-28:

- **Capabilities are capped at 4 per body.**
- **Animated parts are a maybe.** Don't build them now. Nothing in the body format may rule them out.
  On 2026-11-29 the owner asked for walking animations that players make. Nothing is generated. They then asked
  for poses on action buttons, any that a player thinks of rather than a fixed set, and then for parts that move by
  themselves. See "The walk, the poses and the loops" below.
- **The drawing canvas handles 64 pixels.**

Read into that by this design, for the owner to confirm or change:

- The cap is 4 parts that hold items and 4 that move the body, counted separately.
- A marking made for a 64 body is itself 64 pixels square.

## As built

Steps 0 to 4 are built. Where the code differs from the plan below, and why:

- **Rooms.** Since 2026-12-31 the modes, the inspector and the doll bar described here and below are five rooms: Paint, Build,
  Dress, Animate and Check. The canvas, the layer list and four small dolls stay in place, and the panel on the right holds
  only the room's tools, the rare ones in a fold. The module README has what is where and under which name. What a tool does,
  and what is saved, didn't change. The window is at least 1024x576, for a 1280x720 screen at a UI scale of 1.25.
- **The canvas stayed in `CustomMarkings`**, with the frame strip, the colour sampler and the library window: they
  know nothing of bodies, and the library window and the creator's tiles use them too. Only the editor window moved,
  split into a partial per panel. The old builder and its test are gone.
- **Opening a marking** while the studio is open on the same character adds it beside what is open.
- **Layout.** Tools are left of the canvas and colours above the inspector, so the inspector alone scrolls. The
  dolls pick the facing, so there are no facing tiles. The window is at least 1240x690, for a 1280x720 screen.
- **Clothing is a mode of its own**, next to Draw and Arrange, and the wears figure moved there from the part's
  inspector. A limb is dressed in all garments at once, with the hand or foot on it: as a part of the figure, wrapped,
  under clothing or bare, or by its kind. With no limb picked, **All by kind** dresses the whole body. A choice per limb
  and garment, which it was at first, is seventeen times four on a taur; that is behind **For each garment**, with a
  note on why a limb shows no cloth. Wrapping a limb there goes for the uniform and the suit: a suit that encloses the
  body hides the uniform, and a barrel wrapped in that alone was naked in every hardsuit. A limb dressed differently in
  each garment is listed garment by garment, as no button is lit for it. The canvas colours each limb as the part of the figure it takes cloth from and
  hatches the ones that wear none. Four more dolls wear a uniform, armor, a hardsuit and a coat, as a choice that suits
  one may look wrong in another. What a limb wears follows its kind and side until it is set by hand.
- **A part's gear mount** is picked in its inspector, beside Holds and Carries. Its anchor starts in the middle of the
  part's art, **Place...** goes to it in Anchors mode, and dressed dolls wear the mount's sample gear.
- **Helmet up** has the dolls wear what their clothing folds away (`ToggleableClothing`, `ModSuit`). Only the server makes those
  pieces, so the studio spawns them from the prototypes the suit names.
- **Depth and order per facing** are behind the part's Advanced button.
- **Mode keys are Shift+1 to Shift+5.** 1 to 3 already pick the marking's layer, and there is no M1.
- **Dressed** shows a preview doll on the canvas with what was drawn since it was baked on top, so clothing over the
  picked layer is only seen once the doll catches up, 0.12 seconds after the stroke.
- **Bones** show while drawing and arranging only; anchors and the frame have their own marks.
- **Saving** is two buttons. Save keeps the library and what the character already wears up to date; Save and wear
  puts on everything open. A new marking is only worn after the second.
- **A row of the layer list** keeps its control while the list is refilled, so leaving the name box by clicking a row
  still picks that row.
- **On by default.** The owner chose on 2026-11-28 to keep `wg.body_rig.enabled` true.
- **The windowed layout check** (step 4) is done by the owner; only headless layout tests were run before it.
- **Kinds in play.** A `Moves` part that isn't a leg counts for standing and speed (`LegEntities`), for consciousness
  (`LegsGone`) and for crawling.
- **A new custom body is read off a doll** of the character, so it changes nothing to look at: the species' parts with
  the legs it has, the eyes, and every marking as decoration. Those wear `Under`, a wear that leaves the part out of
  a garment's map, since a map that tried to dress a snout would pull the collar onto it. Hair stays the game's own,
  on its anchor, and the genital layers are never copied. A look that doesn't fit in 24 parts is merged with its
  neighbours, and the canvas is 64 only when something reaches out of 32.
- **A species marking can be added later.** It is read off a doll of the species' body, as a new custom body is, and
  put right over the limb it belongs on: the picked part if it is of that kind and side, else the first that is, else
  the torso. Each facing moves it by how far the middle of that limb is from where the species has it.
- **Player text is Simplified Technical English** (ASD-STE100): short sentences with one instruction each, the active
  voice, no contractions, and one word for one meaning ("select", "attach", "a maximum of").
- **Colour is one of three** (as drawn, skin, eyes) in the byte that held the skin flag, so stored bodies read as
  before and keep their hashes.
- **Arrange moves every facing** as it would see the move: mirrored from behind, up and down only from the sides. The
  parts that hang from the one moved, and their held items and gear, go along. Both are check boxes, on by default.
- **Copies** take along what hangs from the part, draw right under what they copy and are set off from it, so a copy
  can be seen and grabbed.
- **The checklist** gives nothing for the template of any round-start species; a test holds it to that.
  Selecting a task leaves the frame of an animation that is picked, as tasks are done on the body as it stands.
- **Parts and sharing.** A part is stored as a body that is only valid with `Limits.Loose`, so nothing that reads
  worn bodies takes it. Shared entries show as last saved. Nobody but their owner can change them; opening one
  starts a new body.
- **Drafts** are local files, one for each character slot on each server and account. One that waits to be recovered is
  put aside rather than written over, and losing the connection closes the studio with its work kept. A draft's
  library entry is only kept when the library still has it with the same hash, so an older one never saves over
  anything.

- **A body segment** kind came after the plan; see `Docs/_WG/BodyRig/DESIGN.md`.

Known limits:

- A marking's glow and shader don't carry over to the part it becomes, and it no longer follows changes to it in the creator. Ears, wings and tails that the species draws
  over clothing draw over helmets too.
- Other readers look for legs by type and don't see a tail that carries the body: limping from wounds
  (`WoundDamageComponents.MobilityParts`), the chassis panel, the synthetic HUD and the NPC medic among them.
- 64 art placed on the hair doesn't follow the hair anchor.
- Erase masks exist for 32 art only.
- A 64x64 PNG imported as a marking is read as a 32 sheet; a part's PNG has to be four whole canvases.

## Where it stood

- `CustomMarkings` is merged. Its editor (`CustomMarkingEditorWindow`, about 1500 lines) has:
  - pencil, eraser, fill and picker, line drawing, mirror and side mirroring, undo;
  - four facings and up to 32 animation frames with onion skin;
  - Drawing, Erase body and Glow layers.

  It already draws the real body sprite under the art at the marking's depth (`CustomMarkingCanvas.DrawBody`). It
  is fixed at 32x32 (`CustomMarkingRules.FrameSize`).
- `BodyRig` is built but not merged (branch `add/custom-bodies`). Its builder (`BodyRigBuilderWindow`) is a form:
  - number fields for the frame and anchors;
  - PNG import as the only source of art;
  - a flat part list with a parent dropdown;
  - small preview dolls.

  Seen in a real client:
  - the preview is tiny while half the window is empty;
  - hint lines are clipped;
  - anchor fields are unlabelled;
  - nothing shows what is attached to what.

  The studio replaces this window, so don't polish it.
- A part's `Role` (`None`, `Torso`, `Head`, `Arm`, `Hand`, `Leg`, `Foot`, `Tail`) decides everything it does.
  `Tail` spawns no body part, so a tail is only drawn. A body with no legs keeps its species' base speed and never
  falls (`RequiredLegs` 0 makes `UpdateMovementSpeed` return early).

## The model

### Parts: kind and capabilities

`BodyRigPart.Role` becomes two things:

- **Kind**: which body part it is in play, and what surgery, wounds and severing see. The values are the same as
  `Role`, and each maps to the Shitmed `BodyPartType` of that name. `None` is decoration that follows its parent and
  has no body part. Rules as now: exactly one `Torso`, at most one `Head`.
- **Capabilities**, flags on any part whose kind is not `None`, `Torso` or `Head`:
  - **Holds**: the part is a hand in play. It is always on for `Hand`, as the body system adds a hand for every hand
    part, and is allowed on any other kind, so a tail or a tentacle can hold items.
  - **Moves**: the part carries the body. It is always on for `Leg` for the same reason, and is allowed on any other
    kind, so a tail can be what a body moves on.

Kinds keep doing what Shitmed does with them: gloves need a `Hand` and shoes a `Foot`. So a tail that holds items
wears no glove, and a body that moves on a tail wears no shoes or magboots. That cost is real and needs no extra
rule.

Caps, in shared validation: holders at most `wg.body_rig.max_holders` (4) and movers at most
`wg.body_rig.max_movers` (4). They replace `max_hands` and `max_legs`, which are unmerged, so rename them freely.

### Parts: skin colour

A part flag **Skin**: the part's art is multiplied by the character's skin colour when baked, as species parts are
tinted. A body made from a species template has it on for every part, so the same body fits characters with
different skin. The skin colour goes into the baked variant's key, beside the hash and the present-parts bitmask.

### Templates from any species

`BodyRigHuman.Template` becomes a template from the character's own species. It builds one part per base layer of
the species' `HumanoidSpeciesBaseSprites`, using the species' own art untinted, with Skin on. The kinds, sides,
parents and wears are those the human template sets now. A species whose base sprites don't have the ten layers
falls back to the human template.

### Bodies in the library

As built, every saved body is offered to every character. Give library entries the same character scope as markings
(`Slot`, null for every character; the library window's All characters toggle). The migration is unmerged, so
change it rather than adding a second one.

### The body format

The codec is unmerged, so change it freely. Add a version byte after the magic. A part has a frame count, always 1:
the frames of an animation turned out to belong to the body, which version 5 adds at the end.

### The walk, the poses and the loops

- The frames are the body's, up to `wg.body_rig.max_frames`. In each, a part can be moved, or drawn again, or both.
  A frame starts as the body stands, so a part left alone costs nothing and follows later edits of the standing art.
- A pose is an animation its player names. It starts over after its last frame, stays at it, or lets the body stand
  again, and is kept while the body moves or not. There is no fixed set, and nothing says what a pose is for.
- A loop belongs to a part: any but the torso, and none that wears clothing in the body's depth or hangs from one that
  loops. It plays always, when the body stands or moves, or with a button. A part may have several. The inspector says
  why a part can have none, and in a loop's frames only its part can be changed.
- The walk, the talk and the poses together have at most 64 frames, the loops another 32 and all of them 128 parts
  drawn again. Raised from 32 and 48 on 2026-12-06, when players redrawing every part of a frame hit the old cap. Stored
  bodies are read against these, so they can't be lowered again without losing bodies.
- On the dolls a loop rests until its frame is picked or it is played. Playing the walk or a pose plays the loops too.
- A loop goes with its part when that is kept in the library, added to a body, mirrored or removed.
- A panel at the top of the inspector picks what is edited: the standing body or one of the frames. The tools are the
  same for both, so there is no separate animator. Arrange moves the part and what hangs from it. Draw makes the part
  its own art in that frame.
- Clothing, anchors, the human frame, order and attachments are the same in all frames. Those modes ask for Standing.
- Moves are kept apart from the art, so a part moved off the canvas and back loses nothing. One drawn again in
  that frame does lose what leaves the canvas, as standing art does. Moving the standing art
  moves what was drawn again with it. Taking a part out leaves its move to what hung from it, and a twin moves as seen
  in a mirror.
- A part taken from another body brings its moves only where both have an animation of that name and as many frames. A part kept in the library by
  itself has none.

### Markings

- Marking art gets a canvas size, 32 or 64. 64 is offered only while the character wears a 64 body. A 32 marking
  worn on a 64 body draws in the frame, as now.
  - This changes merged storage. Add the column with a migration named `WolfgateMarkingCanvas`, defaulting to 32.
  - Make the hash cover the size.
  - Keep old art valid byte for byte.
- On a custom body, a marking's pixels are owned by the body's parts. `CustomMarkingSections.Build` already takes
  any number of parts and an opacity function, so feed it the body's parts in draw order. A lost part then takes
  its marking pixels with it, and `wg.custom_markings.body_reach` cuts to the custom body's outline. Section maps
  are sized by canvas.
- Erase body is not offered on a custom body: the player edits the part itself. A marking with an erase mask worn on
  a custom body ignores the mask.

## Drawing on a custom body

Marking layers sit by placement around the three composites. This also fixes the known gap where a marking draws
under `body`.

| Placement | Goes |
|---|---|
| Behind | under `behind` |
| Skin, Hands, UndergarmentTop, UndergarmentBottom | over `body`, under the jumpsuit |
| Hair | with the hair, at the hair anchor |
| Front | over `front` |

A 64 marking is offset like the composites, so the frame's centre is the entity's position.

## Gameplay of capabilities

- **Holds** on a `Hand` part works as now. On another kind, the module calls `HandsSystem.TryAddHand` for the part:
  - named after its slot as hands are now;
  - located by the part's side: left, right, or middle;
  - removed when the part is detached or lost.

  Grep for who handles hand removal on part detach before subscribing anything. Only one system may subscribe a
  given (component, event) pair.
- **Moves**: the part gets the species leg's `MovementBodyPartComponent` values and joins `BodyComponent.LegEntities`
  through a `SharedBodySystem` partial, beside `WgSetRequiredLegs`. It leaves when detached. `RequiredLegs` is the
  number of movers.
  - Speed stays the average over movers, so more movers are not faster. Losing one of four costs a quarter of the
    speed, where a human loses half for one leg. Accepted.
  - Check every reader of `LegEntities` (standing, crawling, `WolfmedCrawlSystem`) with a mover that is not a leg.
- **No movers**: as now, base speed and never falls.

## The studio

### Opening it

- The creator's Custom markings card keeps its quick list (wear and take off). Its draw and edit actions open the
  studio on that marking.
- The Body card's Custom body button opens the studio with the body picked.
- The studio is one window at a time, through a UI controller (as `CustomMarkingUIController`), and edits the
  profile open in the creator.

### Layout

```
+---------------------------------------------------------------------------------------------+
| Library v  [name.................]  Save  Wear  Undo Redo                                  X |
+----------------------+--------------------------------------------------+-------------------+
| LAYERS               |                                                  | TOOLS             |
| Body: Lizard (custom)|                                                  |  pencil fill ...  |
|  v Torso    [core]   |                                                  | COLOURS           |
|    v R arm           |          the character, one facing,             |  ...              |
|       R hand [holds] |          large, editable layer on top            | INSPECTOR         |
|    > L arm           |          bones, anchors, frame on demand         |  kind      [Arm v]|
|    Head     [head]   |                                                  |  [x] holds items  |
|    Tail     [moves]  |                                                  |  [ ] moves body   |
| MARKINGS (2/4)       |                                                  |  wears  (doll)    |
|    Stripes  on body  |                                                  |  depth S N E W    |
|    Glow eyes on head |  S N E W   frames ======                         |  [x] skin colour  |
| + part  + marking    |                                                  |                   |
+----------------------+--------------------------------------------------+-------------------+
| PREVIEW  [S] [N] [E] [W] dolls   outfit [Security v]  slots [x][x]...   | 2 hands . 1 mover |
|                                                                          | ! Too many holders|
+---------------------------------------------------------------------------------------------+
```

- **Layers**:
  - **The tree**: the body's parts as a tree by parent, so what attaches to what is the tree itself. Each row has a
    visibility toggle, the name, chips for the kind and capabilities, and a chip for its depth in the shown facing.
    Drag a row onto another to attach it there, between rows to reorder.
  - **Markings**: listed under the tree, each with its placement. The count and the cap (`max_worn`) are shown.
  - **Species body**: the tree shows the species' parts locked, with one action: **Make custom body**. It builds
    the species template and keeps the markings worn.
- **Canvas**: the character as the game draws it, in the shown facing, at the largest whole zoom that fits.
  - The mouse wheel zooms in from there around the cursor, and dragging with the middle button moves the view. Other
    art of the same size keeps the zoom.
  - The picked layer is drawn editable and the rest as they are. An Isolate toggle dims the rest.
  - The canvas grows out of `CustomMarkingCanvas`: it already draws the real body under the art. Generalise it to a
    canvas size and to editing a part's art inside a body.
  - Ctrl+click picks the top part or marking under the cursor.
  - The canvas has four modes:
    - **Draw**: the existing tools, on the picked layer.
    - **Arrange**: drag the picked part's art to move it; the arrow keys nudge it.
    - **Anchors**: each rigid slot and each holder's held item shown as a pin with a sample item drawn at it, to drag
      per facing. "Same in all facings" and "mirror east to west" are buttons. The picked item is drawn over
      the others, and a Fade Others toggle, off at first, dims those.
    - **Frame**: drag the human frame on a 64 canvas.
  - **Bones**: in every mode, a line joins each part's centre to its parent's, and hovering a part highlights its
    parent and children.
- **Inspector**: what the picked layer is.
  - **For a part**:
    - name and kind;
    - Holds and Moves, greyed with a tooltip saying why where they aren't allowed or the cap is reached;
    - side;
    - wears: a small human figure whose ten parts are clicked to choose, not a dropdown;
    - depth and order per facing as one row of four cells;
    - Skin;
    - import and export PNG.
  - **For a marking**: placement, frames, glow, and the editor's other options as today.
- **Preview**: four live dolls in the real renderer, with an outfit picker and slot toggles. The canvas has a
  Dressed toggle that draws the chosen outfit on it too, so clothing following a part is seen while drawing it.
  Rebake on edit after a short pause; the largest body bakes in about 13 ms.
- **Status**:
  - a capability summary ("2 hands, 1 mover, head");
  - validation errors from the shared rules, the same as the server gives; clicking one picks the part at fault.
- **Library**: one dropdown for bodies and markings, with the character scope toggle. It uses the existing save,
  delete and block paths of each module.

Keep the marking editor's shortcuts and add M1 to M4 for the canvas modes. Every string goes through Fluent. A
disabled control says why in its tooltip, as the marking editor does. Don't name controls `CloseButton`,
`ContentsContainer`, `TitleLabel` or `WindowHeader`.

### Built from the marking editor

Move `CustomMarkingEditorWindow`, `CustomMarkingCanvas`, the frame strip and the library window into
`Content.Client/_WG/CharacterStudio` and grow them. Don't write a second editor. Split the window into partials by
panel; it is already too long for one file. `BodyRigBuilderWindow` is deleted once the studio covers it, and
`BodyRigBuilderTest` becomes a studio test.

## Steps

One pull request each. Stop after each for review.

0. **Land BodyRig.** The staged work, with `wg.body_rig.enabled` off by default so nothing player-facing ships yet
   (on since the studio was built: see As built).
   Its PR is the base the rest builds on.
1. **Model.**
   - kinds and capabilities;
   - the caps;
   - Skin;
   - species templates;
   - body library scope;
   - the codec version and frame count.

   Tests in `Content.Tests/_WG/BodyRig`:
   - a template from each species with base sprites validates;
   - 5 holders or 5 movers are refused;
   - Holds on a `Torso` is refused;
   - skin-tinted bakes differ only in colour.
2. **Capabilities in play.** Holds and Moves on any kind. Integration tests:
   - a body moving on one tail stands, moves at species speed and falls when the tail is severed;
   - a tail that holds items gives a hand, and losing it drops the item;
   - four holders give four hands.
3. **Canvas and 64 markings.**
   - the canvas generalised to 32 and 64;
   - marking art with a canvas size (`WolfgateMarkingCanvas`);
   - section maps from a custom body's parts;
   - placement order on a custom body.

   Tests: old 32 art round-trips unchanged, and a marking pixel on a severed part is hidden.
4. **The studio.** The window above, replacing both editors. Its test drives it as a player:
   - make a custom body from the species;
   - draw on a part;
   - attach a part by dragging its row;
   - set Holds on a tail;
   - add a marking;
   - save and wear.

   Check the layout in a real windowed client before asking for review.
5. **Later, each on its own:**
   - bandages and treatments on custom bodies;
   - species clothing states (Vox) on custom bodies;
   - pivots for lying down, and seat anchors.

## Traps

- **Sandbox.** Client and Shared code runs in the sandbox, and the compiler doesn't check it. A real client's
  typecheck is the only check. Known failures:
  - u8 literals;
  - `stackalloc`;
  - reading an `Image<T>` by index;
  - `Convert.ToInt32(object)`.
- **Pixel reading.** The studio reads pixels on every edit. Go through the client's pixel span reader, never the
  indexer.
- **Subscriptions.** Only one system may subscribe a given (component, event) pair. Hands, legs and markings already
  have listeners; grep before subscribing.
- **Storage.** `MemoryContentRoot` can't be unmounted, and the resource cache never forgets. Keep loading baked RSIs
  outside the cache, as BodyRig does, and cap what the studio's live rebakes leave behind.
- **Preview dolls.** A `SpriteView`'s direction override is invisible to systems. Set the sprite's own direction
  override on the studio's dolls and canvas, as the builder does now.
