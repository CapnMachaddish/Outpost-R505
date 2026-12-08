# 07: Contract sites on planet signals, waypoints across maps

**Modules:** Contracts and PlanetSignals (server, shared and client). **Depends on:** none. Read `README.md` in this
folder first. This brief touches Client and Shared, so the client sandbox check in `AGENTS.md` applies.

## 1. Contract sites don't show on planet signals

Expedition sites are marked on the planet signal display: `AddSites`
(`Content.Server/_WG/PlanetSignals/WGPlanetSignalsSystem.cs:187-205`) passes the grid of the ship running the
expedition in `WGPlanetSignal.Expedition` (`Content.Shared/_WG/PlanetSignals/WGPlanetSignalsComponent.cs:24-31`), and
the client draws that site green with an arrow for the crew whose ship it is
(`Content.Client/_WG/PlanetSignals/ShuttleNavControl.PlanetSignals.cs:21-81`). A site a contract holds gets nothing.

`WGPlanetPoiSite.ContractClaim` holds the contractor's home station, not the crew, so it can't tell the client whose
contract it is. The crew's ships are known, though: `contract.Markers` (`WGContractSystem.Markers.cs`) is keyed by
the grid of every crew ship that has the contract's waypoint.

**Fix:**

- Extend `WGPlanetSignal` so a site can carry the ship grids of the crew running a contract on it, the way
  `Expedition` carries one ship. Add a public query on `WGContractSystem` that returns, for a ground and a site
  index, the ships with a marker for the live contract holding that site.
- The client draws a contract site the way it draws an expedition site, for viewers on one of those ships, in its
  own colour so the two can be told apart.
- Other viewers learn no more than expeditions already show them.

## 2. Waypoints vanish when the ship is on another map

A contract's waypoint is placed with the map of its target (`WGWaypointSystem.Place`,
`Content.Server/_WG/Waypoints/WGWaypointSystem.cs:86-115`). The client skips waypoints on other maps
(`Content.Client/_WG/Waypoints/ShuttleNavControl.Waypoints.cs`, near line 211: `waypoint.Map != mapNet`). A crew in
open space with a planetside contract sees no waypoint at all until it reaches the planet's ground map.

**Fix:** in `UpdateMarkers` (`WGContractSystem.Markers.cs:89-119`), place each ship's waypoint for that ship's map.

- The ship is on the ground map, or on another layer of the same planet (air layers share the ground's planet
  network; see `WGPlanetLayerComponent.Network` and `WGOrbitLayerComponent`, and how `WgArrived` in
  `SalvageSystem.WGPlanetExpeditions.cs:404-449` decides "same world"): point at the site. For a layer other than the
  ground, use the same position on that layer, if positions line up across layers. Check this first.
- The ship is on the sector map: point at the planet's own entity or orbit on that map. Find how planets appear on
  the sector map (`StarSystemMapSystem.Wolfgate.cs`, `WGPlanetNetworkComponent`).
- `Place` already moves an existing waypoint when its target changes. Keep one waypoint per ship per contract.

Do the same for space objectives whose target is on another map only if it falls out of the same change with no
extra work. Otherwise leave them alone.

## Tests

- A server test: for a planetside contract, a crew ship on the sector map gets a waypoint on the sector map, and a
  ship on the planet's ground map gets one at the site.
- A server test that the signal for a contract-held site carries the crew ship's grid.
- Start a real client and grep its log for `Sandbox violation`. Integration tests don't run the sandbox.

## Out of scope

Revealing hidden sites, and Planetary Warrant signals (brief 13).
