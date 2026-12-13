# 14: Expeditions join the world's flow

**Module:** PlanetExpeditions (`Content.Server/_WG/PlanetExpeditions/SalvageSystem.WGPlanetExpeditions.cs`, an
upstream partial that keeps the upstream namespace). **Depends on:** 02. Part 4 also uses 12. Read `README.md` in this
folder first.

## 1. Offers favour the world the crew is on

`WgTryOfferPlanetMissions` (L68-128) shuffles every free site on every world and offers the first `MissionLimit` (5).
A crew already on a planet usually gets sites on other worlds.

**Fix:** find the world the station's ships are on: the planet network of any grid in `StationDataComponent.Grids`,
through `WGPlanetLayerComponent.Network` on its map. `WgArrived` (L404-449) shows how to tell "same world" across
layers. If there is one, fill up to 3 of the 5 offers from that world's free sites first, then the rest from other
worlds.

## 2. Standing on completion

On `WgEnd(..., completed: true)` (L452-473), give +1 standing with `WGContractorColonialDevelopment` to each living
player of the station's crew who is aboard one of the station's ships or within 96 m of the site. Use the public
standing wrapper on `WGContractSystem`. Brief 12 adds it; if it isn't there yet, add it (a thin public method over the
private `AddStanding`, `WGContractSystem.cs:197`).

Don't change the briefcase pay; brief 11 decides that.

## 3. Native wildlife on some expeditions

`WgArmSite` (L217-294) arms every site with the salvage faction's mobs. On some rolls (pick a chance, around 1 in 3,
as a constant), draw the hostile groups from the world's own fauna (`WGContractWorldFaunaPrototype`, the same pool
contracts use: `Light` for the bulk, `Heavy` scaled by difficulty) instead. Objectives stay the faction's, so mission
types keep working. Add a small public accessor on `WGContractSystem` for a world's fauna pool rather than reading
prototypes in two places.

## 4. Follow-up after a clear

When a planet expedition completes on any world but Carcinoma, roll 50%:

- **Follow-up contract:** post a reserved planetside contract (survey, recovery or construct) on the site just cleared,
  for that crew. The contracts code already does this for chain links: `PostFollowUp` and `HoldSite`
  (`WGContractSystem.Operations.cs:892-906`, `WGContractSystem.Planets.cs:139-150`). Add a public method on
  `WGContractSystem` that posts a reserved offer for a crew on a given site, picking from planetside templates whose
  worlds allow that site. Note that `FreeSite` doesn't skip `Cleared` sites, so the cleared site can take it.
- **Warrant ping** (only if brief 12 is merged): radio the crew the world and rough area of the nearest active
  planetary warrant on that world. If brief 12 isn't merged, every roll takes the follow-up contract.

## Tests

Extend `PlanetExpeditionTest`:

- A station whose ship is on a world gets at least 3 of its 5 offers on that world when it has 3 free sites.
- Completing an expedition gives standing to crew on the ship and none to players elsewhere.
- A completed expedition that rolls a follow-up posts a reserved contract on the same site.

Run `PlanetExpeditionTest` and `ContractPlanetTest`.
