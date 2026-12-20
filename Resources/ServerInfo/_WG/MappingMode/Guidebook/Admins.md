  # For Admins

  The mode is the cvar wg.mapping_mode.enabled. Turning it off autosaves and closes every session and sends everyone to the lobby. The limits are cvars under wg.mapping_mode.

  ## Watching Sessions

  Admins see **Observe** in the lobby. It puts you on a private admin map. From there tpto with a player's name reaches any mapper, or use wg_mappingmode_tp. **Return to lobby** in the Mapping window brings you back.

  An admin with the Mapping flag can edit any session's map and isn't held to the limits. The mapping command and the Tools tab's **Save / load maps...** stay admin only.

  ## Commands

  All need the Mapping flag and are admin logged.

  <Table Columns="2">
    <Box HorizontalAlignment="Left">**wg_mappingmode_list**</Box>
    <Box HorizontalAlignment="Left">Every session with its code, owner, members, maps, unsaved changes and last save.</Box>
    <Box HorizontalAlignment="Left">**wg_mappingmode_tp** code</Box>
    <Box HorizontalAlignment="Left">Go to a session's ground level.</Box>
    <Box HorizontalAlignment="Left">**wg_mappingmode_close** code</Box>
    <Box HorizontalAlignment="Left">Autosave a session to its owner's library and close it.</Box>
    <Box HorizontalAlignment="Left">**wg_mappingmode_kick** player</Box>
    <Box HorizontalAlignment="Left">Remove a player from their session.</Box>
    <Box HorizontalAlignment="Left">**wg_mappingmode_save** code</Box>
    <Box HorizontalAlignment="Left">Save a session to its owner's library.</Box>
    <Box HorizontalAlignment="Left">**wg_mappingmode_purge** code prototype</Box>
    <Box HorizontalAlignment="Left">Delete every entity of one prototype on a session's maps. For things that slipped past the limits. Players and observers stay.</Box>
  </Table>
