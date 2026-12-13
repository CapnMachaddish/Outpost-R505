# 05: Construction kit fixes

**Module:** Contracts. **Depends on:** none. Read `README.md` in this folder first.

Construct contracts (`WGContractConstruct`) hand out kits that unfold into machines when set down on the site. The
outpost chain and homestead contracts use them. Three problems:

## 1. Kit examine says "Deliver to an unknown station"

`OnItemExamined` (`WGContractSystem.Objectives.cs:806-826`) always prints `wg-contract-item-examine`
(`Resources/Locale/en-US/_WG/Contracts/contracts.ftl:182`, "Deliver to {$destination}"). A planetside kit has no
`Destination`, so players read "an unknown station".

**Fix:** for a contract with a `PlanetGround` and no `Destination`, show the site and the world instead.
`PlanetNames(contract)` (`WGContractSystem.Planets.cs:283-291`) returns both. Add a second Fluent string; don't
branch inside the existing one.

## 2. Kits unfold on top of anything

The construct check (`WGContractSystem.Operations.cs:454-475`) unfolds a kit the moment `SetDownOnSite`
(`Planets.cs:268-280`) sees it on the ground within reach of the site. It spawns the machine on the kit's tile and
anchors it, even if a wall, machine or another unfolded kit already stands there.

**Fix:** unfold only if the tile is clear. Use the cargo-blocker test the contract code already has
(`CargoBlockers`, `WGContractSystem.Stations.cs:73`, and the anchored-entity check `ClearTileNear` uses). A blocked
kit stays a kit. Tell the holder once, with a popup on the kit, that it needs a clear tile; don't repeat the popup
every check.

## 3. Unfolded machines are free to sell or strip

Kits unfold into real machines (`Resources/Prototypes/_WG/Contracts/entities.yml` near lines 832-868):
`WGContractOutpostBeacon`, `PortableGeneratorPacman`, `SolarPanel`, `Autolathe` and `OreProcessor`. A crew can
unwrench them and sell them, or strip them for parts.

**Investigate:** confirm the exploit in game code. Check whether these machines are sellable (appraisal price,
the cargo sale path) and deconstructable, and how other Frontier, Monolith or Wolfgate content already marks spawned
machines as worthless or not for resale. Grep before adding anything new.

**Fix:** reuse the existing mechanism to make unfolded contract machines worth nothing on sale and give no materials
when deconstructed. Apply it at unfold time to the spawned entity (`built`), not on the base prototypes, so the same
machines bought or built normally are unaffected. They stay usable where they stand.

## Tests

In `ContractPlanetTest`: a kit on a blocked tile doesn't unfold; an unfolded machine appraises at 0; a planetside kit's
examine text names the site and world.

## Out of scope

Drop pods for kits (brief 10). Outpost chain timers (brief 09).
