# CharacterStudio

One editor in the character creator for how a character looks. It edits the bodies of `BodyRig` and the markings of
`CustomMarkings` together, drawn on the character itself. `Docs/_WG/CharacterStudio/DESIGN.md` is the design.

Players open it from the Custom body button of the creator's Body card, or on a marking by drawing a new one or
editing one of theirs. They can draw markings on their species' own body and nothing else, or press **Make It Custom** in
Build to turn the species artwork into editable parts. Hair, facial hair and underwear stay separate.

The window has a rail with five rooms, one for each kind of work. The layer list, the canvas and the four small dolls that
pick the view stay in place; only the panel on the right changes, and it holds just the tools of the room that is open.
Shift+1 to Shift+5 open the rooms and Shift+6 the abilities.

- **Paint**: the pencil, eraser, fill and color picker, a brush 1 to 8 pixels across (- and =), square up to 3 and round
  above, **Both Halves** (M) and **Both Sides** (S), the colors, and for a marking **Where It Sits** and whether the
  drawing, its glow or the body under it is painted. While Both Halves is on, two arrows move the **Middle Line** half a
  pixel at a time in the view shown. **Fade the Layer** fades all of the picked layer at once as one step, for a part in the
  frames that draw it again too. The other shortcuts are the marking editor's.
- **Build**, under **Shape**: what a part is, what it is attached to, its color (the drawing's, the skin's, the eyes' or its
  own, so that art drawn in gray can be shared and colored) and what it goes in front of in each view. Dragging on the
  canvas moves the art, in every view and with what hangs from it unless turned off. With the whole body picked, its name,
  its canvas and the **Standing Spot**, where a human's square sits on a 64 canvas. Under **Abilities**: whether a part holds
  items, carries the body or is a wing, its gear slot, and the organs, only those that fit the part picked.
  **Is the Visor**, on a decoration of a character whose species has one, makes the part's art the outline of the visor's
  screen; see the RaceProtogen module.
- **Dress**, under **Items**: hats, hair, bags, held items, mounted gear, underwear and anatomy are dragged, turned, flipped
  or hidden, on the standing body or in a frame. Under **Clothes**: what each limb is dressed as, in all garments or one by
  one. Under both, the outfit that the dolls wear, with its helmet up if wanted. **Garments of the Outfit** says what it is made
  of; taking something off makes it a **Custom** one, and picking an outfit puts all of it on. **Underwear** hides the
  character's underwear on the dolls and the canvas, in every room; the same box is under **Show**. See the Underwear module.
- **Animate**: the walk, the run and the talk, the poses the body strikes on request and the loops of parts, with their
  frames; or the frames of a marking. A frame that is picked stays picked in Paint and under Items, which then change that
  frame only and say so in a line at the top of the panel, with the frames before and after it.
- **Check**: **Must Fix** lists what keeps the character from being saved or worn, and **Worth a Look** what may have been
  forgotten. A line goes to its part, room and view. **On Purpose** beside a guess takes it out of the count until it is taken
  back. Under them, how much of what a body may have it uses, and what it changes in play next to a human's
  (`BodyRigShapeSystem.Stats`). The number on the rail counts both lists and is red while something must be fixed.

What few people need is under **More** in each panel. It stays open if it is left open, on this computer
(`wg.character_studio.open_folds`), and says how many of its settings were changed. **Find a Tool** searches names, old names
and what tools do, opens the room, the tab and the fold or menu a tool is in, and points at it. `StudioTools` is the one list
of tools: it names the rows of the panels too, so a new tool gets an entry there, its strings in `studio-tools.ftl` and a
`ToolRow` in its panel. Until people know the new names, tooltips say what a tool was called before.

- The **layer list** on the left is the body's parts as a tree, what is attached to what indented under it, with the
  markings under that. Dragging a part onto another attaches it there; at the lower edge of a row it
  goes after that part and draws over it, at the upper edge before and under it. With **Joints** on under **Show**, the canvas
  draws the same attachments as lines. **Add** has a menu of what can be added; beside it are copy, mirror copy, merge and remove.
  Ctrl+click on the canvas picks the part or marking under the cursor.
- **Merge Down** draws a decoration into the part it is attached to, or a marking into the one
  before it with the same placement, and takes it off the list as one step.
- **Anatomy** is listed among the items only for the organs the character has and only while the player is shown
  anatomy at all. It starts where the game puts it; **Carried By** says the part, **Side You See** the side of the art that shows
  in the view, **In Front Of** what it goes over, and **Place by Itself** goes back.
- **On Purpose** is remembered on this computer for each body, by its hash (`wg.character_studio.on_purpose`, `StudioNotes`), and
  in the draft of a body that isn't saved yet. The body itself holds none of it. While the studio is open `StudioDocument`
  numbers the parts, so a guess stays answered when its part is renamed or others are removed.
- `StudioChecklist` makes the guesses. It counts the layers of a limb together, and leaves out a view in which the body hides
  the limb, a part without art that carries others or gear or is only drawn in frames, decoration that hangs from nothing,
  and limbs that wear no clothing. A new guess has to be silent on every species' own body and on what players often mean.
- **Animations** hold frames. Press **New Loop** with a part picked to have that part move by itself, and
  choose under **Plays** when it does. **Rest Between** has it rest a random time, from the shortest to the longest set, and
  **Starts With** has it start with another loop. Played by itself it doesn't wait; the dolls at rest play all loops as in the
  game. Press **Make Frames** for the walk or the talk or **New Pose** for a pose, which gets a name, what comes after its
  last frame, and whether it is kept while moving. Then pick a frame by its number: dragging moves a part there, Paint draws it
  again for that frame only, and **Standing** goes back. Frames have times, can be copied, reordered and played on the dolls
  (Space; `[` and `]` go from one to the next). A pose that is kept while moving has **Make Walk**: its first frame is a copy of
  the pose's last, and **Edit Walk** and **Back to Pose** go between the two. The pose can't stop being kept until its walk is
  deleted. **Turn Items** turns everything on the picked part about a point in a frame, so that a pose needs no place of its own
  for each item, and has the part wear another side of garments than it does standing. **Place Items in This Frame** goes to
  Items, where **In This Frame** hides an item in the view shown, or shows one that the standing body hides.
- **Try It Out**, in Animate (T), has the body walk or run over three by three tiles of floor, dressed as the dolls
  are: straight North, South, East or West with the floor going by under it, or in a **Circle**. **Walk** and **Run** are the
  game's usual speeds, and the box takes any from 0.5 to 8 tiles a second; time can be slowed or paused (Shift+Space).
  A pose that is kept while moving can be picked. **Foot Marks** leaves a mark where each foot stands: one spot for each
  step while the feet keep still, a streak where they slide. The view says which walk plays and what stride would keep the feet
  still. On a wide screen it is a column of its own, and otherwise takes the panel's place. The stride of the walk shown can be
  set there, unless the panel beside it has that walk's.
- **Items** can do more than be moved, turned and flipped. **Only For** gives one kind of item (satchels, tanks, cloaks and so
  on) a place of its own in the slot. **Behind** puts items over or under a part in the view shown, such as a bag under a tail.
  **Side You See** picks the side of the art and **Keep Items in a Box** places each item by its visible pixels: against the
  edge picked under **Held By**, and in its own size, as large as fits or stretched to fill. A frame can have its own of each.
  Held items can go by their **Grip**, where a human's hand holds them in their art, and **Long Items Lie** lays each one level.
  For neckwear, **Drape Over the Back** lays cloaks over the back inside the box, and **Split at the Tail** leaves them
  where they are and only opens them there. The place is found, or set with **Find the Tail** unticked.
- Under Clothes, **Side of the Cloth** and **Turn the Cloth** have a limb wear another side of garments in the view shown: of
  all of them, or of the one picked under **One Garment at a Time**.
- The **dolls** under the canvas are the character as the game draws it. They wear the outfit in Dress and Check, and in the
  other rooms once **Clothes** is on under **Show**. What is wrong with the body is said in the bar at the top, and clicking that
  goes to the part at fault.
- **Tasks** lists all of that and what was likely forgotten: parts drawn in some
  views only, attached to nothing, wearing nothing or holding items nowhere in particular. Each goes to its place.
  The layers of a tail count together: a view one of them draws isn't missing from the others.
- **Wear It** saves everything open and puts it on the character. **Save to Library**, in the menu beside it, keeps what
  changed there and leaves off what the character doesn't wear yet. Organs are in no library, so both put them on. **Save a
  Copy** makes a new item of the picked marking, or else of the body. A save that
  is refused goes to the part at fault. Saving the creator leaves a studio open on the same character as it is.
- The **Library** menu holds saved bodies and markings. **Browse Bodies and Parts** opens the library window: the player's
  bodies and parts, and those other players share, with a
  picture of each. A part is kept with **Save This Part** in Build, and added to a body from there. Bodies and
  parts can also go to a `.wgbody.dat` file in the CharacterStudio folder of the game data, and be read from one.
  **Import a File** in the Library menu reads both, older `.wgbody` files too.
- **Unsaved work** is kept on the player's disk five seconds after an edit (`CharacterStudio/draft-<server>-<account>-<slot>.bin`), and
  offered when the studio opens again after a crash or a lost connection.

A red line in the title bar and in the menu beside Wear It, and one beside Hide under Items, remind players of the rules on
exploits and lore.

Without `wg.body_rig.enabled` the studio only edits markings.

Entry points: `CharacterStudioUIController` (one studio at a time), `CharacterStudioWindow` (a partial per room, `.Rooms` for
what they share and `.Tools` for the rows of tools and Find a Tool),
`StudioDocument` (what is open, and its undo steps), `StudioDraft` (the same as bytes), `StudioBody` (edits of a body;
`.Motion` keeps its frames right),
`StudioChecklist` (what is left to do on one), `StudioLibraryWindow`, `StudioStack` (a custom body
under the pen, drawn part by part), `StudioLayerTree`, `StudioMovementView` (the body moving over a floor: it says how far the
body goes, and `BodyRigSystem.WalkDoll` which frame that shows, by the code that everybody's walk goes by). The canvas, the frame strip and the colour sampler are
`CustomMarkings`' own.

What the cursor does on the canvas (`StudioMode`) follows from the room, its tab, the layer picked and the frame picked; nothing
sets it by itself. `SetMode` opens the room that has a use of the canvas.

How it keeps the picture right: the document never changes in place, so an undo step is a reference, and the dolls
tell what changed by reference too. They catch up 0.12 seconds after an edit, wearing the unsaved body and markings
as drafts the two modules keep for them; the canvas draws the picked layer itself meanwhile. Saving sends one body
or marking at a time with the pauses the server asks for, and what was drawn on meanwhile stays unsaved.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Client

- [`Content.Client/_WG/CharacterStudio/CharacterStudioCVars.cs`](CharacterStudioCVars.cs)
- [`Content.Client/_WG/CharacterStudio/StudioBody.cs`](StudioBody.cs)
- [`Content.Client/_WG/CharacterStudio/StudioBody.Motion.cs`](StudioBody.Motion.cs)
- [`Content.Client/_WG/CharacterStudio/StudioBody.Stride.cs`](StudioBody.Stride.cs)
- [`Content.Client/_WG/CharacterStudio/StudioChecklist.cs`](StudioChecklist.cs)
- [`Content.Client/_WG/CharacterStudio/StudioDocument.cs`](StudioDocument.cs)
- [`Content.Client/_WG/CharacterStudio/StudioDraft.cs`](StudioDraft.cs)
- [`Content.Client/_WG/CharacterStudio/StudioNotes.cs`](StudioNotes.cs)
- [`Content.Client/_WG/CharacterStudio/StudioStack.cs`](StudioStack.cs)
- [`Content.Client/_WG/CharacterStudio/StudioThumbnail.cs`](StudioThumbnail.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioUIController.cs`](UI/CharacterStudioUIController.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Animate.cs`](UI/CharacterStudioWindow.Animate.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Build.cs`](UI/CharacterStudioWindow.Build.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Canvas.cs`](UI/CharacterStudioWindow.Canvas.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Centre.cs`](UI/CharacterStudioWindow.Centre.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Check.cs`](UI/CharacterStudioWindow.Check.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Clothing.cs`](UI/CharacterStudioWindow.Clothing.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.cs`](UI/CharacterStudioWindow.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Draft.cs`](UI/CharacterStudioWindow.Draft.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Drawing.cs`](UI/CharacterStudioWindow.Drawing.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Dress.cs`](UI/CharacterStudioWindow.Dress.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Fit.cs`](UI/CharacterStudioWindow.Fit.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Frames.cs`](UI/CharacterStudioWindow.Frames.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Inspector.cs`](UI/CharacterStudioWindow.Inspector.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Layers.cs`](UI/CharacterStudioWindow.Layers.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Library.cs`](UI/CharacterStudioWindow.Library.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Motion.cs`](UI/CharacterStudioWindow.Motion.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Movement.cs`](UI/CharacterStudioWindow.Movement.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Organs.cs`](UI/CharacterStudioWindow.Organs.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Paint.cs`](UI/CharacterStudioWindow.Paint.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Preview.cs`](UI/CharacterStudioWindow.Preview.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Rooms.cs`](UI/CharacterStudioWindow.Rooms.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Sharing.cs`](UI/CharacterStudioWindow.Sharing.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Tools.cs`](UI/CharacterStudioWindow.Tools.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioCanvasHost.cs`](UI/StudioCanvasHost.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioClothSides.cs`](UI/StudioClothSides.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioDollView.cs`](UI/StudioDollView.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioFold.cs`](UI/StudioFold.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioHighlight.cs`](UI/StudioHighlight.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioLayerTree.cs`](UI/StudioLayerTree.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioLibraryWindow.cs`](UI/StudioLibraryWindow.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioMenu.cs`](UI/StudioMenu.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioMovementView.cs`](UI/StudioMovementView.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioNames.cs`](UI/StudioNames.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioPick.cs`](UI/StudioPick.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioRecoverWindow.cs`](UI/StudioRecoverWindow.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioReplaceWindow.cs`](UI/StudioReplaceWindow.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioSamples.Anatomy.cs`](UI/StudioSamples.Anatomy.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioSamples.cs`](UI/StudioSamples.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioTaskRow.cs`](UI/StudioTaskRow.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioText.cs`](UI/StudioText.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioTools.cs`](UI/StudioTools.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioWearsFigure.cs`](UI/StudioWearsFigure.cs)

### Integration tests

- [`Content.IntegrationTests/Tests/_WG/CharacterStudio/CharacterStudioTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CharacterStudio/CharacterStudioTest.cs)
- [`Content.IntegrationTests/Tests/_WG/CharacterStudio/StudioTailChecklistTest.cs`](../../../Content.IntegrationTests/Tests/_WG/CharacterStudio/StudioTailChecklistTest.cs)

### Unit tests

- [`Content.Tests/_WG/CharacterStudio/StudioBodyMergeTest.cs`](../../../Content.Tests/_WG/CharacterStudio/StudioBodyMergeTest.cs)
- [`Content.Tests/_WG/CharacterStudio/StudioBodyTest.cs`](../../../Content.Tests/_WG/CharacterStudio/StudioBodyTest.cs)
- [`Content.Tests/_WG/CharacterStudio/StudioDocumentTest.cs`](../../../Content.Tests/_WG/CharacterStudio/StudioDocumentTest.cs)

### Prototypes

- [`Resources/Prototypes/_WG/CharacterStudio/outfits.yml`](../../../Resources/Prototypes/_WG/CharacterStudio/outfits.yml)

### Localization

- [`Resources/Locale/en-US/_WG/CharacterStudio/character-studio.ftl`](../../../Resources/Locale/en-US/_WG/CharacterStudio/character-studio.ftl)
- [`Resources/Locale/en-US/_WG/CharacterStudio/studio-tools.ftl`](../../../Resources/Locale/en-US/_WG/CharacterStudio/studio-tools.ftl)

### Docs

- [`Docs/_WG/CharacterStudio/DESIGN.md`](../../../Docs/_WG/CharacterStudio/DESIGN.md)

## Non-modular edits

- [`Content.Client/Lobby/LobbyUIController.cs`](../../Lobby/LobbyUIController.cs): the next one in the slot starts anew

<!-- WOLFGATE-GENERATED END -->
