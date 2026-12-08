# 02: Expeditions hold their site

**Module:** PlanetExpeditions (`Content.Server/_WG/PlanetExpeditions`). **Depends on:** none. Pairs with 01, which
puts contract leftovers in the same list. Read `README.md` in this folder first.

## The bug

A planet ground loads its terrain in chunks around players. An expedition claimed for a site nobody is near arms the
site on terrain that may not be there yet:

- `WgSiteTiles` (`SalvageSystem.WGPlanetExpeditions.cs:297-320`) skips empty tiles. On an unloaded site it finds
  none, so `WgArmSite` (`L217-294`) places no objectives.
- `WgTryClaimPlanetMission` (`L134-193`) then treats the site as having no room: it sets `site.Expeditions = false`,
  which removes the site from expeditions for the rest of the round (`L154-166`).
- Rock laid later can also bury objectives that did spawn.

Contracts already solve this. `ClaimSite` (`Content.Server/_WG/Contracts/WGContractSystem.Planets.cs:114-117`) holds
the site's chunks with `_biome.WgHoldArea((ground, biome, grid), site.Bounds)` and keeps them in
`contract.HeldChunks`. `ReleaseSite` (`L222-226`) releases them, except chunks another contract still holds.

## Fix

1. In `WgTryClaimPlanetMission`, hold the site's area before `WgArmSite`, the same way `ClaimSite` does. Read
   `BiomeSystem.WgHoldArea` first. If it loads chunks asynchronously instead of right away, arming has to wait for
   them; handle that, for example by arming on the first update after the area is loaded, and say which way you
   went in the PR.
2. Store the held chunks on `WGPlanetExpeditionActive` (`WGPlanetExpeditionComponent.cs`).
3. Release them in `WgRelease` (`L479-506`), except chunks a contract or another expedition still holds on that
   ground. Contract chunks are private to `WGContractSystem`. Add a small public query there (for example
   `HeldChunksOn(EntityUid ground)`), or move the "is this chunk still held" check somewhere both systems can call.
   Don't duplicate the hold bookkeeping.
4. When the claim succeeds, delete the site's living `Leftovers` and any leftovers that aren't mobs before arming,
   as the offer path does at `L84-94`. Keep dead mobs.
5. `SalvageSystem` is an upstream partial that keeps the upstream namespace. Name its new dependencies with the
   `_wg` prefix, as the file already does.

Keep the "no room" fallback. Once the area is held it should only trigger on sites that really have no floor.

## Tests

Extend `Content.IntegrationTests/Tests/_WG/PlanetExpeditions/PlanetExpeditionTest.cs`:

- Claiming a site with no player near it places objectives and leaves `site.Expeditions` true.
- Ending the mission releases its chunks, but not chunks a contract on the same ground still holds.
- A claim removes living leftovers already on the site.

Run `PlanetExpeditionTest` and `ContractPlanetTest`.

## Out of scope

Expedition offers, pay and standing (briefs 11 and 14).
