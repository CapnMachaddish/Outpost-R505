  # Selecting and Editing

  Press 3 for Select mode. M, or **Enable selection tools** in the Tools tab, also turns it on and off.

  ## Selecting

  - **Click an entity**: select it.
  - **Click bare floor**: select that tile and everything on it.
  - **Shift+click**: add or take out an entity or a tile.
  - **Drag**: select every tile in the box and everything on them. The drag can start in space; it takes the first grid it reaches.
  - **Right click**: drop the drag, then the paste, then the selection. Escape drops the selection.

  Selected tiles travel with the selection. Moving, rotating, mirroring, copying and deleting take the floor too.

  ## Editing

  <Table Columns="2">
    <Box HorizontalAlignment="Left">**Drag the selection**</Box>
    <Box HorizontalAlignment="Left">Move it. R while dragging turns it.</Box>
    <Box HorizontalAlignment="Left">**R**</Box>
    <Box HorizontalAlignment="Left">Rotate clockwise</Box>
    <Box HorizontalAlignment="Left">**F**</Box>
    <Box HorizontalAlignment="Left">Mirror left to right</Box>
    <Box HorizontalAlignment="Left">**Shift+F**</Box>
    <Box HorizontalAlignment="Left">Mirror top to bottom</Box>
    <Box HorizontalAlignment="Left">**Delete**</Box>
    <Box HorizontalAlignment="Left">Delete it</Box>
    <Box HorizontalAlignment="Left">**Ctrl+C**</Box>
    <Box HorizontalAlignment="Left">Copy</Box>
    <Box HorizontalAlignment="Left">**Ctrl+X**</Box>
    <Box HorizontalAlignment="Left">Cut</Box>
    <Box HorizontalAlignment="Left">**Ctrl+V**</Box>
    <Box HorizontalAlignment="Left">Paste</Box>
  </Table>

  The Tools tab has the same actions as buttons.

  Paste shows a preview on the cursor. R turns it. Click to put it down. Shift+click puts it down and keeps the preview for another copy. Right click drops it. A paste in space lands on the grid it was copied from, or on the nearest grid if that one is gone.

  Mirroring flips rotations, pipe fittings and one-sided decals. Lopsided sprites, such as a chair's armrest or a sign's text, keep their look.

  ## Undo

  Ctrl+Z undoes, Ctrl+Y or Ctrl+Shift+Z redoes. It works in every mode and covers placing, erasing, tiles, decals, shapes, pipes, links and the selection tools.

  - Each mapper has their own history of 30 steps. The oldest go first.
  - History is lost when you disconnect.
  - Adding or removing a z-level can't be undone.
  - A mob that was erased can't be brought back, and mobs can't be copied.

  ## Size Limits

  A selection or an erase covers at most 4096 tiles. One copy, paste, delete or undo step touches at most 2000 entities, contents included. A copy or paste carries at most 4096 decals. Anything over a limit is refused whole.

  ## Whole Grids

  Every grid on the Grids tab has a **Delete** button, and **Delete the grid under me** picks the grid you are over. Either one takes you to the grid and shows its tiles and entities in red, then asks you to confirm. Undo brings it back. Grids over 256 by 256 tiles have to be selected and deleted in parts.

  **Hide walls** in the Tools tab hides every wall for you, so you can see and click what's behind them.
