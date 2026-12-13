# 09: Planetside boards and turn-in pads

**Modules:** Contracts and PlanetCargoHubs (plus PlanetCities for Crocus). **Depends on:** 03, which reworks
`BoardFor`. Read `README.md` in this folder first.

## Goal

A crew working a planet can take planetside contracts, pick up their cargo and hand in their deliveries without
flying back to a space station.

## What exists

- Boards are `WGContractBoardComponent` entities with a board tag. There is one tag today, `WGContractBoards.Central`
  (`Content.Shared/_WG/Contracts/WGContractPrototype.cs:61-65`). `BoardStation()` (`WGContractSystem.Stations.cs:60`)
  finds the Central board's station; offers aren't posted at all without it.
- Deliveries count when the item is on the destination station: `OnStation` (`WGContractSystem.Objectives.cs:898-901`)
  compares the owning station.
- Cargo hubs are generated maps: `Tools/_WG/PlanetCargoHubs/hubs.py` writes
  `Resources/Maps/_WG/PlanetCargoHubs/cargo_hub_triple.yml` and `cargo_hub_twin.yml`, placed by
  `WGPlanetCargoHubSystem` (`Content.Server/_WG/PlanetCargoHubs`).
- Crocus is a planet city (`Resources/Prototypes/_WG/PlanetCities/crocus.yml`, `Content.Server/_WG/PlanetCities`).
- The outpost chain (`Contracts/caelestinus.yml` near lines 769-900, and the USSP copy in `Contracts/factions.yml`): link
  1 claim, 2 clearance, 3 power (construct, 25 min), 4 fab (construct, 25 min), 5 hold (download), 6 commission
  (`WGContractSupply`, delivered to the contractor's home, Central).

## Changes

1. **Planetside boards.** Add a contract board to each cargo hub (through `hubs.py`, then regenerate both maps) and
   to Crocus. A planetside board lists the planetside offers for its own world, from every contractor, and hands out
   their cargo. Decide how it gets its list (a second tag, or a component marking the board as planetside with its
   world) and keep Central's board unchanged.
2. **Board choice.** `BoardFor` (after brief 03) prefers a planetside board on the same world as the offer's site
   when the player is on that world, for planetside offers only.
3. **Turn-in on the planet.** Planetside `WGContractRecovery` and `WGContractSupply` contracts count delivery at the
   contractor's station or at any cargo hub or built outpost on the same world as the site. Add one helper next to
   `OnStation` that answers "is this item at a valid turn-in for this contract"; don't scatter the rule.
4. **Built outposts.** An unfolded `WGContractOutpostBeacon` or `WGContractColonyFabCore` counts as a turn-in pad for
   its own chain's later links: items set down within a few tiles of it are delivered.
5. **Outpost chain.** Link 6 (`WGContractOutpostCommission` and `WGContractUSSPOutpostCommission`) delivers to the
   outpost site or a hub on its world, not to Central. Raise links 3 and 4 from 25 to 35–40 minutes, since their kits
   still come from a board.

Keep pay as it is. Only the place of delivery changes.

## Tests

In `Content.IntegrationTests/Tests/_WG/Contracts`:

- A planetside board on a world lists that world's planetside offers and none for other worlds.
- A planetside recovery item handed in at a hub on its world completes the contract.
- The outpost chain's commission link completes at the outpost.

Run the hub generator's own checks if `Tools/_WG/PlanetCargoHubs` has any, render both hub maps, and boot a headless
server to check the hubs still place.

## Out of scope

Drop pods and extraction beacons (brief 10). Pay changes (brief 11).
