# 15: Cavern contracts

**Module:** Contracts. **Depends on:** 01, so site cleanup works before a second kind of site is added. Read
`README.md` in this folder first.

## Goal

Planetside contracts that send a crew down into a world's cavern (depth -1): clear a nest, or recover something
from deep underground.

## What exists

- Caverns: `Content.Server/_WG/Caverns`. `WGCavernSystem.TryGetCavern(surface, out cavern)` finds the cavern
  prototype under a surface, and `OnLowerLayers` spawns the cavern map as depth -1 of the planet network. Players get
  down through natural mouths (`WGCavernMouthSystem*.cs`) or stairs they build (`WGCavernStairsSystem*.cs`). Read the
  module README for how mouths are placed and claimed.
- Planetside contracts today stand on surface POI sites only: `WGContractPlanet` (`Content.Shared/_WG/Contracts/WGContractPlanet.cs`)
  picks a world, and `ClaimSite` (`WGContractSystem.Planets.cs:85-125`) claims a site on `WGPlanetPoiComponent.Sites`,
  holds its chunks with `BiomeSystem.WgHoldArea`, and spawns natives with `SpawnNatives`. Objectives use `FreeTile`,
  `Reachable` and `SiteFocus` (`WGContractSystem.Objectives.cs:992-1220`).
- Caverns have no POI site list.

## Design

- Add an option on `WGContractPlanet` (for example `cavern: true`) instead of new objective types where you can. A
  cavern clear is a `WGContractClear` whose site is underground; a cavern recovery is a `WGContractRecovery` whose
  item lies underground. Add new objective types only if the existing ones can't take a cavern site cleanly; say why
  in the PR if you do.
- **Cavern site:** pick a walkable chamber in the cavern map within a short walk of a natural mouth. Hold its chunks the
  same way `ClaimSite` does (check the cavern map has a `BiomeComponent` `WgHoldArea` works on). Store what's needed on
  `WGContract` so `ReleaseSite` releases it, and so markers point at it. Brief 07 handles markers across maps; if it
  isn't merged, point the marker at the mouth on the surface.
- **Spawns:** the world's cavern fauna if caverns have their own; else the world's `WGContractWorldFaunaPrototype`.
  New target or item entities (an underground nest, a surveyor's black box, a deep-vein relic core) go in
  `Resources/Prototypes/_WG/Contracts/entities.yml`, with `WG` prefixes.
- **Templates:** a few cavern templates, tiers 2–4, from contractors that fit (Marshals for clears, Anomalous Lab or
  Colonial Development for recoveries). Write their pay into the templates, somewhat above the surface template of
  the same tier for the danger. No multiplier code; see brief 11.
- Carcinoma stays excluded (`ExcludedWorlds`).

## Tests

In `ContractPlanetTest`:

- A cavern clear claims a chamber near a mouth, spawns its targets underground, and completes when they die.
- Releasing it releases the cavern chunks.
- The new templates pass `ContractRewardCeilingTest`.

Run the YAML linter once at the end.
