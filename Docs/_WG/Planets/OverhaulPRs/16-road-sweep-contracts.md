# 16: Road sweep contracts

**Module:** Contracts. **Depends on:** 01. Read `README.md` in this folder first.

## Goal

A planetside contract that sends a crew down a world's roads, best done in a ground vehicle: reach 3–4 points along the
road network. Each point may set off a roadside ambush or turn up a small cache.

## What exists

- Space sweeps: `WGContractSweep` (`Content.Shared/_WG/Contracts/WGContractObjectives.cs:27`) picks `Points` waypoints
  (`PickPoints`) and counts a point reached within `Range`. Markers follow `NextPoint(contract)`
  (`WGContractSystem.Markers.cs`).
- Roads: `WGPlanetPoiComponent.RoadTiles` (`Content.Server/_WG/PlanetPois/WGPlanetPoiComponent.cs:57`) holds a world's
  road tiles. Road patrols trace routes along them (`PatrolRoute` and `TraceRoad`, `WGPlanetPoiSystem.Vehicles.cs:184-230`).
  Roads exist on Asclepiu, Merak, Fervidus and Thrascias.
- Vehicles: `_WG/Vehicles`. `WgArrived` (`SalvageSystem.WGPlanetExpeditions.cs:435-440`) shows how to tell that a driven
  vehicle is somewhere.

## Design

- Prefer giving `WGContractSweep` a planetside mode (its `Planet` field set, points picked along roads) over a new
  objective type. If that turns out awkward, add `WGContractPlanetSweep` and say why in the PR.
- **Points:** 3–4 road tiles on one world, spaced along a connected stretch of road, so the route is one drive. Hold
  each point's chunks only while it's the next one.
- **Reaching a point:** a crew member on foot or a vehicle they drive is within range.
- **Events at a point:** a chance of an ambush (world fauna, or the road patrol's faction where it fits) or a small
  cache. Spawns join `contract.Spawned` so brief 01's cleanup removes them.
- **Templates:** two or three, tiers 2–3, from contractors that fit (Marshals, a faction that runs patrols). Pay
  written into the templates; no multiplier.

## Tests

In `ContractPlanetTest`:

- A road sweep on Asclepiu picks its points on road tiles of one connected road.
- Driving or walking to each in turn completes it.
- The new templates pass `ContractRewardCeilingTest`.

Run the YAML linter once at the end.
