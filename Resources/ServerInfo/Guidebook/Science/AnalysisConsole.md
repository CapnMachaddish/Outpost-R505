  # Analysis Console

  The Analysis Console is a device used to interface with artifacts. It can be used to check nodes, their triggers and effects, and extract points.

  <Box>
    <GuideEntityEmbed Entity="ComputerAnalysisConsole" Caption="Analysis Console"/>
  </Box>

  The console displays detailed information about each node in the artifact’s tree structure. This includes:
  - **ID:** Unique identifier for use with the Node Scanner.
  - **Class:** The layer name, nodes on the same layer share it.
  - **Status:**
  - *[color=red]Locked[/color]* by default.
  - *[color=plum]Active[/color]* when first triggered.
  - *[color=lime]Unlocked[/color]* if a deeper node is reached (prevents manual activations).
  - **Durability:** Number of manual activations available.
  - **Effect:** What happens when the node activates or is manually triggered.
  - **Triggers:** Required actions to unlock the node.
  - **Server:** Choose the research server where extracted points are sent.
  - **Extract Points:** Extracts points from nodes unlocked since the last extraction.
