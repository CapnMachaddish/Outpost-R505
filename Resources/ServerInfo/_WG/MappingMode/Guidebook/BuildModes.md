  # Build Modes

  Press 1 to 9, or click a mode on the mode bar. The Keys tab lists the mouse actions of every mode.

  <Table Columns="3">
    <Box HorizontalAlignment="Left">**1**</Box>
    <Box HorizontalAlignment="Left">Place</Box>
    <Box HorizontalAlignment="Left">Put down what you picked in the palette.</Box>
    <Box HorizontalAlignment="Left">**2**</Box>
    <Box HorizontalAlignment="Left">Erase</Box>
    <Box HorizontalAlignment="Left">Remove one thing, or everything in a box.</Box>
    <Box HorizontalAlignment="Left">**3**</Box>
    <Box HorizontalAlignment="Left">Select</Box>
    <Box HorizontalAlignment="Left">Select, move, rotate, mirror, copy and paste.</Box>
    <Box HorizontalAlignment="Left">**4**</Box>
    <Box HorizontalAlignment="Left">Fill</Box>
    <Box HorizontalAlignment="Left">Flood connected tiles with your tile.</Box>
    <Box HorizontalAlignment="Left">**5**</Box>
    <Box HorizontalAlignment="Left">Shape</Box>
    <Box HorizontalAlignment="Left">Draw a line, rectangle or circle.</Box>
    <Box HorizontalAlignment="Left">**6**</Box>
    <Box HorizontalAlignment="Left">Pick</Box>
    <Box HorizontalAlignment="Left">Eyedropper.</Box>
    <Box HorizontalAlignment="Left">**7**</Box>
    <Box HorizontalAlignment="Left">Template</Box>
    <Box HorizontalAlignment="Left">Move and scale the PNG template.</Box>
    <Box HorizontalAlignment="Left">**8**</Box>
    <Box HorizontalAlignment="Left">Pipe</Box>
    <Box HorizontalAlignment="Left">Draw gas pipes and place atmos devices.</Box>
    <Box HorizontalAlignment="Left">**9**</Box>
    <Box HorizontalAlignment="Left">Link</Box>
    <Box HorizontalAlignment="Left">Signal links, device lists and access.</Box>
    <Box HorizontalAlignment="Left">**0**</Box>
    <Box HorizontalAlignment="Left">Tools</Box>
    <Box HorizontalAlignment="Left">Wrench, bolts, weld, lock, panel and door.</Box>
  </Table>

  Right click drops a drag in progress. Escape drops what you're doing; press it again to go back to Place. Picking anything in the palette or the quick-select bar switches to Place, so pick first, then change mode.

  ## Place (1)

  - **Left click**: place what you hold.
  - **Right click**: erase the entity under the cursor if you hold an entity, the tile if you hold a tile. Holding a decal, it erases decals.
  - **Middle click**: eyedropper.
  - **R** or **Ctrl+wheel**: turn it. Decals turn by 90 degrees.
  - **Escape**: stop placing.

  Properties has the placement mode and **Replace**, as in the spawn menu.

  ## Erase (2)

  Set what it removes under **Erase** in Properties: Everything (the default), Entities, Tiles or Decals. The cursor readout shows the current choice.

  - **Click**: remove one thing. Everything takes the entity under the cursor, or the tile when there is none.
  - **Drag**: remove everything of that kind in the box.
  - **Right click**: open **Delete under cursor**, a list of what's there by name and prototype. Pick one to remove it.

  ## Select (3)

  Click or drag to select, then move, turn, mirror, copy or delete. See Selecting and editing.

  ## Fill (4)

  Hold a tile. Click a tile on a grid and every connected tile of that type becomes yours. See Shapes, fill and erase.

  ## Shape (5)

  Drag a line, rectangle or circle of the tile or entity you hold. See Shapes, fill and erase.

  ## Pick (6)

  Click anything. You hold it, at its rotation, and go back to Place. A click on bare floor picks the floor tile.

  ## Template (7)

  Drag the template image. See Templates and references.

  ## Pipe (8)

  Drag to lay pipes. See Atmos and pipes.

  ## Link (9)

  Click machines to wire them up. See Wiring.

  ## Tools (0)

  Pick a tool in Properties, then click. The line by the cursor says what it would change.

  - **Wrench** anchors or unanchors. Anchoring snaps it to its tile and refuses a tile that's already blocked.
  - **Bolts** bolts or unbolts a door. No power needed.
  - **Weld** welds or unwelds a door, vent, scrubber or locker. Close it first.
  - **Lock** locks or unlocks a locker, crate or machine.
  - **Panel** opens or closes a maintenance panel.
  - **Door** opens or closes a door straight away. Unweld it first.

  Every click is one undo step. Ghosts don't get hands: use Test map to try things with a real character.

  ## Other Keys

  <Table Columns="2">
    <Box HorizontalAlignment="Left">**Ctrl+Z**</Box>
    <Box HorizontalAlignment="Left">Undo</Box>
    <Box HorizontalAlignment="Left">**Ctrl+Y**, **Ctrl+Shift+Z**</Box>
    <Box HorizontalAlignment="Left">Redo</Box>
    <Box HorizontalAlignment="Left">**Ctrl+S**</Box>
    <Box HorizontalAlignment="Left">Quicksave to your library</Box>
    <Box HorizontalAlignment="Left">**Page Up**, **Page Down**</Box>
    <Box HorizontalAlignment="Left">Go up or down a level</Box>
    <Box HorizontalAlignment="Left">**M**</Box>
    <Box HorizontalAlignment="Left">Selection on or off</Box>
    <Box HorizontalAlignment="Left">**Tab**</Box>
    <Box HorizontalAlignment="Left">Next tool in Link mode</Box>
  </Table>
