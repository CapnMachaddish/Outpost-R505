# 04: Field-data terminal and ground marker

**Module:** Contracts. **Depends on:** none. Read `README.md` in this folder first.

## Report #1993 (Major): "the field station data contract doesn't seem to spawn a terminal"

ASF's field-station data contract (`WGContractAsfPlanetFieldData`, a planetside `WGContractDownload` in
`Resources/Prototypes/_WG/Contracts/Contracts/asf.yml`) sent the player to a site on Merak with no terminal on it.

## Where to look

- The terminal is placed by `StartDevice` (`WGContractSystem.Operations.cs:301-315`), on a tile from `FreeTile`,
  `ScanTiles` and `Reachable` (`WGContractSystem.Objectives.cs:992-1220`).
- The site is claimed by `ClaimSite` (`WGContractSystem.Planets.cs:85-125`), which holds the site's chunks.
- The terminal is `WGContractDataTerminal` (`Resources/Prototypes/_WG/Contracts/entities.yml:638-667`).
- The download checks the terminal every tick (`Operations.cs:509-533`) and fails with `wg-contract-reason-device-lost`
  if it's gone. The player saw no failure, so the terminal most likely existed but couldn't be found or reached.
- The ground waypoint for a download points at `contract.Site`, the middle of the site's bounds
  (`WGContractSystem.Markers.cs:76-83`), not at the terminal. `WreckGrid` is null on a planet.

## Investigate first

Reproduce on Merak in a test. Find whether the terminal spawns in a sealed room, under rock laid after spawning,
outside the site, or gets destroyed by fauna or weather before anyone arrives. State the cause in the PR.

## Fix

1. Fix the cause you found. If it's placement, the terminal goes only on a tile a player can walk to from the
   site's open ground.
2. The terminal can't be destroyed by fauna or weather before a crew member first reaches it. Pick the smallest way
   that works (for example, damage immunity removed on arrival) and keep it on the contract's entity only.
3. On a planet, the marker for a download (and any other device objective that has a `Targets` entity) points at the
   device's tile once it exists, not at the middle of the site.

## Tests

In `ContractPlanetTest`: a planetside download on each world that takes downloads spawns its terminal on a reachable
tile inside the site, and the marker points at it.

## Out of scope

Download waves and bosses (brief 01) and markers across maps (brief 07).
