Ship "VNS-Botania", version v0205_20261214-182551_manual, exported from Wolfgate mapping mode.
Unzip this file on the repository root; every file lands where the game expects it:

  Resources/SharedMaps/_WG/Community/vns_botania.yml: the ship's grid.
  Resources/Prototypes/_WG/Community/vns_botania.yml: the vessel WGVNSBotania and the gameMap that gives it a station.
  README.txt: this file.

- The saved files passed the repository's map check for this kind of export.
- These vessel fields were guessed from the grid, not set in the wizard: category, engine. Check them.
- The price is 127747; the grid appraised at 59542. The shipyard test wants the price at or over the appraisal.
- Run the shipyard tests (Content.IntegrationTests, VesselShipyardTest) before opening a pull request.

Issues report (Ship check, 1 issue) at export time:

Warnings:
  - The grid has no name of its own.
      Name the grid in its properties; the export uses the map name while it is unnamed.
