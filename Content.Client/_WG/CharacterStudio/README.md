# CharacterStudio

One editor in the character creator for how a character looks. It edits the bodies of `BodyRig` and the markings of
`CustomMarkings` together, drawn on the character itself. `Docs/_WG/CharacterStudio/DESIGN.md` is the design.

Players open it from the Custom body button of the creator's Body card, or on a marking by drawing a new one or
editing one of theirs. They can draw markings on their species' own body and nothing else, or press **Make custom
body** to turn the species artwork into editable parts. Hair, facial hair and underwear stay separate.
**Add a species marking** adds other markings as decorations. Use **Anchors** to fit standard garments, or
**Move decoration to underwear** to detach an older garment as a drawing. See the Underwear module.

- The **layer list** on the left is the body's parts as a tree, what is attached to what indented under it, with the
  markings under that. Dragging a part onto another attaches it there; at the lower edge of a row it
  goes after that part and draws over it, at the upper edge before and under it. The canvas draws
  the same attachments as lines while a part is being drawn or moved.
- The **canvas** has five modes: Draw, Arrange (move the art, in every facing and with what hangs from it unless
  turned off), Clothing (what each limb is dressed as,
  in all garments or one by one), Anchors (drag, turn, flip or hide hats, hair, bags, held items, mounted gear and anatomy, on the standing body or in a frame, and size all but hair and anatomy as the body stands) and Frame (where a human's square sits on a 64
  canvas), picked with Shift+1 to Shift+5. Ctrl+click picks the part or
  marking under the cursor; the marking editor's other shortcuts are kept. The pencil, eraser and glow draw with a
  brush 1 to 8 pixels across (over the canvas, or - and =), square up to 3 and round above; fill is unchanged.
  While mirror drawing is on, two arrows under **Facing** move the mirror line half a pixel at a time in the view shown.
- **Anatomy** is listed among the anchors only for the organs the character has and only while the player is shown
  anatomy at all. It starts where the game puts it; **On** says the part, **View** the side of the art that shows in the
  facing, **Draw** what it is in front of, and **Automatic position** goes back.
- **Merge down**, under the layer list, draws a decoration into the part it is attached to, or a marking into the one
  before it with the same placement, and takes it off the list as one step.
- The **inspector** says what the picked layer is: a part's kind, whether it holds items or carries the body, its color
  (as drawn, the skin's, the eyes' or a custom one, so that art drawn in gray can be shared and colored), its gear mount, and under Advanced where it draws; a marking's placement, frames and **Opacity**, which fades all of it at once as one
  step. A part has the same Opacity, which also fades the frames that draw it again, so a species marking added as
  decoration can be made see-through.
- **Visor**, on a decoration part of a character whose species has one, makes the part's art the outline of the visor's screen.
  **Edit faces and screen** opens the visor editor beside the studio. See the RaceProtogen module.
- **Animations**, at the top of the inspector, holds the frames the game plays while the character walks or talks, and the poses
  it strikes on request, and the loops of parts. Press **New loop** with a part picked to have that part move by itself, and
  choose under **Plays** when it does. Press **Make frames** for the walk or the talk or **New pose** for a pose, which gets a name, what comes after its
  last frame, and whether it is kept while moving. Then pick a frame by its number: Arrange moves a part there, Draw draws it again for that frame only,
  and **Standing** goes back. Frames have times, can be copied, reordered and played on the dolls (Space; `[` and `]`
  go from one to the next).
- The **dolls** at the bottom are the character as the game draws it, in an outfit, with its helmet up or its underwear off if wanted, and pick the facing. What is
  wrong with the body is said beside them, and clicking that goes to the part at fault.
- **Tasks**, in the body's inspector, lists all of that and what was likely forgotten: parts drawn in some
  facings only, attached to nothing, wearing nothing or holding items nowhere in particular. Each goes to its place.
  The layers of a tail count together: a view one of them draws isn't missing from the others.
- **Body stats** lists what the body changes in play next to a human's (`BodyRigShapeSystem.Stats`). It is a column of its
  own on a screen with room for one, and otherwise takes the inspector's place until something is picked.
- The **library** at the top holds saved bodies and markings. Save keeps what changed there; Save and wear also puts
  everything open on the character. Organs are in no library, so both put them on. Save as new makes a new item of the picked marking, or else of the body. A save that
  is refused goes to the part at fault. Saving the creator leaves a studio open on the same character as it is.
- **Browse...** opens the library window: the player's bodies and parts, and those other players share, with a
  picture of each. A part is kept with **Keep part** in its inspector, and added to a body from there. Bodies and
  parts can also go to a `.wgbody.dat` file in the CharacterStudio folder of the game data, and be imported from one.
  Older `.wgbody` files import too.
- **Unsaved work** is kept on the player's disk five seconds after an edit (`CharacterStudio/draft-<server>-<account>-<slot>.bin`), and
  offered when the studio opens again after a crash or a lost connection.

A red line in the title bar, and one in the anchors' inspector, remind players of the rules on exploits and lore.

Without `wg.body_rig.enabled` the studio only edits markings.

Entry points: `CharacterStudioUIController` (one studio at a time), `CharacterStudioWindow` (a partial per panel),
`StudioDocument` (what is open, and its undo steps), `StudioDraft` (the same as bytes), `StudioBody` (edits of a body;
`.Motion` keeps its frames right),
`StudioChecklist` (what is left to do on one), `StudioLibraryWindow`, `StudioStack` (a custom body
under the pen, drawn part by part), `StudioLayerTree`. The canvas, the frame strip and the colour sampler are
`CustomMarkings`' own.

How it keeps the picture right: the document never changes in place, so an undo step is a reference, and the dolls
tell what changed by reference too. They catch up 0.12 seconds after an edit, wearing the unsaved body and markings
as drafts the two modules keep for them; the canvas draws the picked layer itself meanwhile. Saving sends one body
or marking at a time with the pauses the server asks for, and what was drawn on meanwhile stays unsaved.

<!-- WOLFGATE-GENERATED START -->
<!-- Generated by python Tools/_WG/Ci/modules.py --write. Don't edit by hand. -->

## Files

### Client

- [`Content.Client/_WG/CharacterStudio/StudioBody.cs`](StudioBody.cs)
- [`Content.Client/_WG/CharacterStudio/StudioBody.Motion.cs`](StudioBody.Motion.cs)
- [`Content.Client/_WG/CharacterStudio/StudioChecklist.cs`](StudioChecklist.cs)
- [`Content.Client/_WG/CharacterStudio/StudioDocument.cs`](StudioDocument.cs)
- [`Content.Client/_WG/CharacterStudio/StudioDraft.cs`](StudioDraft.cs)
- [`Content.Client/_WG/CharacterStudio/StudioStack.cs`](StudioStack.cs)
- [`Content.Client/_WG/CharacterStudio/StudioThumbnail.cs`](StudioThumbnail.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioUIController.cs`](UI/CharacterStudioUIController.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Canvas.cs`](UI/CharacterStudioWindow.Canvas.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Clothing.cs`](UI/CharacterStudioWindow.Clothing.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.cs`](UI/CharacterStudioWindow.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Draft.cs`](UI/CharacterStudioWindow.Draft.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Drawing.cs`](UI/CharacterStudioWindow.Drawing.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Frames.cs`](UI/CharacterStudioWindow.Frames.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Inspector.cs`](UI/CharacterStudioWindow.Inspector.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Layers.cs`](UI/CharacterStudioWindow.Layers.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Library.cs`](UI/CharacterStudioWindow.Library.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Motion.cs`](UI/CharacterStudioWindow.Motion.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Organs.cs`](UI/CharacterStudioWindow.Organs.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Preview.cs`](UI/CharacterStudioWindow.Preview.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Sharing.cs`](UI/CharacterStudioWindow.Sharing.cs)
- [`Content.Client/_WG/CharacterStudio/UI/CharacterStudioWindow.Stats.cs`](UI/CharacterStudioWindow.Stats.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioCanvasHost.cs`](UI/StudioCanvasHost.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioDollView.cs`](UI/StudioDollView.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioLayerTree.cs`](UI/StudioLayerTree.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioLibraryWindow.cs`](UI/StudioLibraryWindow.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioPick.cs`](UI/StudioPick.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioRecoverWindow.cs`](UI/StudioRecoverWindow.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioReplaceWindow.cs`](UI/StudioReplaceWindow.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioSamples.Anatomy.cs`](UI/StudioSamples.Anatomy.cs)
- [`Content.Client/_WG/CharacterStudio/UI/StudioSamples.cs`](UI/StudioSamples.cs)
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

### Docs

- [`Docs/_WG/CharacterStudio/DESIGN.md`](../../../Docs/_WG/CharacterStudio/DESIGN.md)

## Non-modular edits

None.

<!-- WOLFGATE-GENERATED END -->
