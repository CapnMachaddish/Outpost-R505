# 03: PDA accepts drop at the right board

**Module:** Contracts. **Depends on:** none. Read `README.md` in this folder first.

## Report #1975 (Major): "contract crates didnt spawn when accepting from a PDA"

A player accepted a tier 4 hauling contract ("Insured convoy", delivering to TSF-CIV "Stellar Blessing") from a PDA.
They couldn't find the crates, or the crates never spawned.

## What the code does

- A PDA accept (`WGContractSystem.Ui.cs:87`) picks the board with `BoardFor` (`Ui.cs:100-126`). It takes any board
  carrying the contractor's board tag and scores it by distance when it's on the player's map. A board on another
  map scores `float.MaxValue / 2`, so when the player is somewhere with no matching board (a planet, a ship on
  another map), every board ties and the first one the query returns wins. Caelestinus Central alone has several
  boards (the plaza and the dock arms).
- Courier cargo (`Objectives.cs:344-360`) spawns at `Anchor(origin)` when the template's `from` is a station, and at
  `BoardDrop(board)` when it is `Board` (`Objectives.cs:89-101`, `contract.Origin` stays null then).
  `BoardDrop` is in `WGContractSystem.Stations.cs:79-91`.
- The accept message (`wg-contract-accepted`, `contracts.ftl:134`) never says where the cargo is.

## Investigate first

Find the "Insured convoy" template and check its `from`. Reproduce a PDA accept of it from the plaza, from a dock arm,
from a ship in space and from a planet, and note where the crates land each time. State in the PR which case lost the
crates. If the cause isn't the board choice, fix the real cause.

## Fix

1. `BoardFor` prefers, in order: a matching board on the player's own station or grid; the contractor's board on the
   station `BoardStation()` returns (the Central plaza for Central contracts; find how the plaza board differs from the
   dock-arm boards, and add a flag on `WGContractBoardComponent` if nothing tells them apart); then the nearest board
   on the player's map.
2. If the cargo can't be placed, the accept fails cleanly: the offer stays posted, no deposit is taken, and the player
   gets a popup saying why. Check what happens today when `BoardDrop` returns null mid-start.
3. The accept message names the station, and the board, where the cargo waits. If it isn't on the player's map, the
   message says so. Add the Fluent strings under `Resources/Locale/en-US/_WG/Contracts`.

## Tests

In `Content.IntegrationTests/Tests/_WG/Contracts`, add or extend a fixture: accepting a board-pickup courier from a PDA
on a ship away from Central puts the crates at Central's primary board, and the accept message names it.

## Out of scope

Planetside boards (brief 09). Don't change which boards exist or what they list.
